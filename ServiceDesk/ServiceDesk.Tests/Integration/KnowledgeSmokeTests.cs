using System.Net;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// SDS-315 — BİLGİ BANKASI SMOKE
//
// KnowledgePublishing'deki saf kuralların EKRANDA da uygulandığını doğrular:
// yaşam döngüsü (taslak → onay → yayın), sürüm geçmişi ve geri alma,
// "faydalı / faydalı değil" oyu ve aramanın görünürlük kapsamı.
// UAT tablosu: E bölümü K-07…K-11.
//
// Saf kuralların kendisi KnowledgePublishingTests / KnowledgeUsageTests'te;
// burada HTTP → filtre → controller → veritabanı yolu sınanıyor.
//
// Her senaryo KENDİ makalesini açar: seed'deki makaleyi değiştirmek aynı
// sınıftaki başka senaryoyu etkilerdi.
//
// NOT (arama): bellekteki SQLite'ın lower() fonksiyonu yalnızca ASCII
// harfleri küçültür. Arama ile eşleşmesi beklenen başlıklar bu yüzden ASCII
// kelimelerle yazıldı (aynı tercih ServiceDeskFactory seed'inde de var).
public class KnowledgeSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public KnowledgeSmokeTests(ServiceDeskFactory factory) => _f = factory;

    private static string Ek() => Guid.NewGuid().ToString("N")[..6];

    // id boş / 0 → yeni makale
    private async Task<int> MakaleKaydetAsync(TestBrowser yazan, int id, string baslik, string govde,
                                              int? categoryId = 4)
    {
        var r = await yazan.PostFormAsync("/Knowledge/Edit", "/Profile",
            ("id", id.ToString()), ("title", baslik), ("body", govde),
            ("categoryId", categoryId?.ToString() ?? ""));

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/Knowledge/Details", r.Location());

        return _f.Query(db => db.KnowledgeArticles.AsNoTracking().Single(a => a.Title == baslik).Id);
    }

    private KnowledgeArticle Makale(int id) =>
        _f.Query(db => db.KnowledgeArticles.AsNoTracking().Single(a => a.Id == id));

    private List<KnowledgeArticleRevision> Surumler(int id) =>
        _f.Query(db => db.KnowledgeArticleRevisions.AsNoTracking()
            .Where(r => r.ArticleId == id).OrderBy(r => r.VersionNo).ToList());

    // Taslak yazıp onaya gönderir; makale onay kuyruğunda kalır
    private async Task<int> OnayaGonderilmisTaslakAsync(TestBrowser yazan, string baslik)
    {
        var id = await MakaleKaydetAsync(yazan, 0, baslik, "Taslak icerik: adim adim cozum.");

        var r = await yazan.PostFormAsync("/Knowledge/Submit", "/Profile", ("id", id.ToString()));
        Assert.StartsWith("/Knowledge/Details", r.Location());

        return id;
    }

    private async Task OnaylaAsync(TestBrowser admin, int id)
    {
        var r = await admin.PostFormAsync("/Knowledge/Approve", "/Profile", ("id", id.ToString()));
        Assert.StartsWith("/Knowledge/Details", r.Location());
        Assert.Equal(KnowledgeArticleStatus.Published, Makale(id).Status);
    }

    // Taslağı yayına kadar taşır: yazan destek personeli, onaylayan yönetici
    private async Task<int> YayindaMakaleAsync(TestBrowser agent, TestBrowser admin, string baslik)
    {
        var id = await OnayaGonderilmisTaslakAsync(agent, baslik);
        await OnaylaAsync(admin, id);
        return id;
    }

    // ───── K-07: taslak yaz → onaya gönder ───────────────────────────────

    [Fact]
    public async Task K07_taslak_yazilir_ilk_surumu_olusur_ve_onaya_gonderilir()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var baslik = $"Parola sifirlama adimlari {Ek()}";

        var id = await MakaleKaydetAsync(agent, 0, baslik, "1) Portaldan giris yapin 2) Profilim ekranini acin.");

        // Yeni makale TASLAK doğar; yazarı oturumdaki personel
        var makale = Makale(id);
        Assert.Equal(KnowledgeArticleStatus.Draft, makale.Status);
        Assert.Equal(_f.UserIdOf(ServiceDeskFactory.Agent), makale.AuthorId);
        Assert.Null(makale.SubmittedAt);
        Assert.Null(makale.ApprovedAt);

        // İlk kaydetme bir sürüm bırakır (md. 7.5.3.2)
        var surumler = Surumler(id);
        Assert.Single(surumler);
        Assert.Equal(1, surumler[0].VersionNo);
        Assert.Equal("İlk sürüm", surumler[0].Note);

        // Onaya gönderme ekranda da çalışıyor
        var r = await agent.PostFormAsync("/Knowledge/Submit", "/Profile", ("id", id.ToString()));
        Assert.StartsWith("/Knowledge/Details", r.Location());

        makale = Makale(id);
        Assert.Equal(KnowledgeArticleStatus.PendingApproval, makale.Status);
        Assert.NotNull(makale.SubmittedAt);
        Assert.Equal(_f.UserIdOf(ServiceDeskFactory.Agent), makale.SubmittedById);

        var html = await agent.GetHtmlAsync($"/Knowledge/Details/{id}");
        Assert.Contains("Makale onaya gönderildi.", html);

        // Aynı makale ikinci kez onaya gönderilemez
        r = await agent.PostFormAsync("/Knowledge/Submit", "/Profile", ("id", id.ToString()));
        html = await agent.GetHtmlAsync($"/Knowledge/Details/{id}");
        Assert.Contains("Makale zaten onay bekliyor.", html);
    }

    [Fact]
    public async Task K07b_onay_bekleyen_makale_son_kullaniciya_gorunmez()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = $"Onay bekleyen kurulum {Ek()}";

        var id = await OnayaGonderilmisTaslakAsync(agent, baslik);

        // Detay: varlığı bile sızdırılmaz (403 değil 404)
        var r = await user.Client.GetAsync($"/Knowledge/Details/{id}");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.DoesNotContain(baslik, await r.Content.ReadAsStringAsync());

        // Liste ve arama: taslak hiç dönmez
        Assert.DoesNotContain(baslik, await user.GetHtmlAsync("/Knowledge"));
        Assert.DoesNotContain(baslik, await user.GetHtmlAsync("/Knowledge?q=kurulum"));

        // Yazarı kendi taslağını görür
        Assert.Contains(baslik, await agent.GetHtmlAsync($"/Knowledge/Details/{id}"));
    }

    // ───── K-08 / K-09: onay yetkisi ─────────────────────────────────────

    [Fact]
    public async Task K08_yonetici_onaylar_makale_yayina_cikar_ve_aramada_gorunur()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var baslik = $"Vpn istemci kurulumu {Ek()}";
        var id = await YayindaMakaleAsync(agent, admin, baslik);

        var makale = Makale(id);
        Assert.Equal(KnowledgeArticleStatus.Published, makale.Status);
        Assert.NotNull(makale.ApprovedAt);
        Assert.Equal(_f.UserIdOf(ServiceDeskFactory.Admin), makale.ApprovedById);

        var html = await admin.GetHtmlAsync($"/Knowledge/Details/{id}");
        Assert.Contains("Makale onaylandı ve yayına alındı.", html);

        // Artık son kullanıcıya açık: detay, liste ve arama
        Assert.Contains(baslik, await user.GetHtmlAsync($"/Knowledge/Details/{id}"));
        Assert.Contains(baslik, await user.GetHtmlAsync("/Knowledge?q=vpn"));
    }

    [Fact]
    public async Task K09_destek_personeli_onaylayamaz()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await OnayaGonderilmisTaslakAsync(agent, $"Destek onaylamasin {Ek()}");

        // Onay ucu yalnızca yöneticide: süzgeç isteği kısa devre yapar
        var r = await agent.PostFormAsync("/Knowledge/Approve", "/Profile", ("id", id.ToString()));
        Assert.Equal("/Dashboard", r.Location());

        Assert.Equal(KnowledgeArticleStatus.PendingApproval, Makale(id).Status);
    }

    [Fact]
    public async Task K09b_yazar_kendi_makalesini_onaylayamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var baslik = $"Yonetici kendi makalesi {Ek()}";

        // Yönetici kendi yazdığı makaleyi onaya gönderir
        var id = await OnayaGonderilmisTaslakAsync(admin, baslik);
        Assert.Equal(_f.UserIdOf(ServiceDeskFactory.Admin), Makale(id).AuthorId);

        var r = await admin.PostFormAsync("/Knowledge/Approve", "/Profile", ("id", id.ToString()));
        Assert.StartsWith("/Knowledge/Details", r.Location());

        // Gözden geçirme ikinci bir göz demektir (md. 7.5.2)
        Assert.Equal(KnowledgeArticleStatus.PendingApproval, Makale(id).Status);

        var html = await admin.GetHtmlAsync($"/Knowledge/Details/{id}");
        Assert.Contains("Kendi yazdığınız makaleyi onaylayamazsınız", html);
    }

    [Fact]
    public async Task K09c_red_gerekcesiz_reddedilemez_gerekce_yazara_iletilir()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var id = await OnayaGonderilmisTaslakAsync(agent, $"Reddedilecek makale {Ek()}");

        // Gerekçesiz red
        await admin.PostFormAsync("/Knowledge/Reject", "/Profile", ("id", id.ToString()), ("note", "  "));
        Assert.Equal(KnowledgeArticleStatus.PendingApproval, Makale(id).Status);
        Assert.Contains("Red gerekçesi yazmanız gerekiyor.",
            await admin.GetHtmlAsync($"/Knowledge/Details/{id}"));

        // Gerekçeli red
        await admin.PostFormAsync("/Knowledge/Reject", "/Profile",
            ("id", id.ToString()), ("note", "Adimlar eksik, ekran goruntusu ekleyin."));

        var makale = Makale(id);
        Assert.Equal(KnowledgeArticleStatus.Rejected, makale.Status);
        Assert.Equal("Adimlar eksik, ekran goruntusu ekleyin.", makale.RejectionNote);

        // Gerekçe yazarın ekranında yazılı
        Assert.Contains("Adimlar eksik", await agent.GetHtmlAsync($"/Knowledge/Details/{id}"));
    }

    // ───── Yayındaki makalenin düzenlenmesi ──────────────────────────────

    [Fact]
    public async Task K08b_yayindaki_makalenin_icerigi_degisince_onaya_geri_doner()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var baslik = $"Yazici kurulumu {Ek()}";
        var id = await YayindaMakaleAsync(agent, admin, baslik);

        // SADECE KAYDET (içerik aynı): durum değişmemeli, yeni sürüm yazılmamalı
        await MakaleKaydetAsync(agent, id, baslik, "Taslak icerik: adim adim cozum.");
        Assert.Equal(KnowledgeArticleStatus.Published, Makale(id).Status);
        Assert.Single(Surumler(id));

        // İÇERİK DEĞİŞTİ: makale onaya geri döner ve yeni sürüm yazılır
        await MakaleKaydetAsync(agent, id, baslik, "Guncellenen icerik: yeni adim eklendi.");

        var makale = Makale(id);
        Assert.Equal(KnowledgeArticleStatus.PendingApproval, makale.Status);
        Assert.Null(makale.ApprovedAt);          // yeni metni kimse onaylamadı
        Assert.Null(makale.ApprovedById);
        Assert.Equal(_f.UserIdOf(ServiceDeskFactory.Agent), makale.SubmittedById);

        var surumler = Surumler(id);
        Assert.Equal(new[] { 1, 2 }, surumler.Select(s => s.VersionNo));
        Assert.Equal("Guncellenen icerik: yeni adim eklendi.", surumler[1].Body);

        // Onaylanana kadar son kullanıcıya kapalı — ekranda da uyarı var
        Assert.Equal(HttpStatusCode.NotFound,
            (await user.Client.GetAsync($"/Knowledge/Details/{id}")).StatusCode);
        Assert.Contains("Onaylanana kadar son kullanıcıya görünmez.",
            await agent.GetHtmlAsync($"/Knowledge/Details/{id}"));
    }

    // ───── K-10: sürüm geri alma ─────────────────────────────────────────

    [Fact]
    public async Task K10_eski_surume_donus_yeni_surum_olarak_kaydedilir_numaralar_atlamaz()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var baslik = $"Surum gecmisi {Ek()}";
        var id = await YayindaMakaleAsync(agent, admin, baslik);

        // Her düzenleme makaleyi onaya düşürüyor; senaryo "YAYINDAKİ makaleyi
        // düzenle, sonra eski sürüme dön" olduğu için arada yeniden onaylanır
        await MakaleKaydetAsync(agent, id, baslik, "Ikinci surum metni.");
        await OnaylaAsync(admin, id);

        await MakaleKaydetAsync(agent, id, baslik, "Ucuncu surum metni.");
        await OnaylaAsync(admin, id);

        var surumler = Surumler(id);
        Assert.Equal(new[] { 1, 2, 3 }, surumler.Select(s => s.VersionNo));

        // Revision ekranı: eski sürümün tam metni + "geri dön" düğmesi
        var ilk = surumler[0];
        var html = await agent.GetHtmlAsync($"/Knowledge/Revision?id={id}&revisionId={ilk.Id}");
        Assert.Contains("Taslak icerik: adim adim cozum.", html);
        Assert.Contains("Bu sürüme geri dön", html);

        // Geri dönüş: yeni SÜRÜM olarak kaydedilir, numara atlamaz
        var r = await agent.PostFormAsync("/Knowledge/Revert", "/Profile",
            ("id", id.ToString()), ("revisionId", ilk.Id.ToString()));
        Assert.StartsWith("/Knowledge/Details", r.Location());

        surumler = Surumler(id);
        Assert.Equal(new[] { 1, 2, 3, 4 }, surumler.Select(s => s.VersionNo));
        Assert.Equal("1. sürüme geri dönüldü", surumler[3].Note);
        Assert.Equal(ilk.Body, surumler[3].Body);
        Assert.Equal(ilk.Body, Makale(id).Body);

        // Geri dönüş de bir değişikliktir: makale yeniden onay bekler
        Assert.Equal(KnowledgeArticleStatus.PendingApproval, Makale(id).Status);
        Assert.Contains("1. sürüme geri dönüldü; makale yeniden onay bekliyor.",
            await agent.GetHtmlAsync($"/Knowledge/Details/{id}"));
    }

    [Fact]
    public async Task K10b_ayni_icerikli_surume_donus_yeni_surum_uretmez()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var baslik = $"Ayni surum {Ek()}";
        var id = await MakaleKaydetAsync(agent, 0, baslik, "Tek ve degismeyen metin.");

        var guncel = Surumler(id).Single();

        var r = await agent.PostFormAsync("/Knowledge/Revert", "/Profile",
            ("id", id.ToString()), ("revisionId", guncel.Id.ToString()));
        Assert.StartsWith("/Knowledge/Details", r.Location());

        // Geçmiş aynı metnin kopyalarıyla şişmez
        Assert.Single(Surumler(id));
        Assert.Contains("1. sürüm makalenin şu anki haliyle aynı.",
            await agent.GetHtmlAsync($"/Knowledge/Details/{id}"));
    }

    [Fact]
    public async Task K10c_baska_makalenin_surumu_ile_icerik_tasinamaz()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var a = await MakaleKaydetAsync(agent, 0, $"Birinci makale {Ek()}", "Birinci makalenin metni.");
        var b = await MakaleKaydetAsync(agent, 0, $"Ikinci makale {Ek()}", "Ikinci makalenin metni.");

        var bninSurumu = Surumler(b).Single();

        var r = await agent.PostFormAsync("/Knowledge/Revert", "/Profile",
            ("id", a.ToString()), ("revisionId", bninSurumu.Id.ToString()));
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);

        Assert.Equal("Birinci makalenin metni.", Makale(a).Body);
        Assert.Single(Surumler(a));
    }

    // Son kullanıcı sürüm geçmişini hiç açamaz (yayındaki makalenin bile)
    [Fact]
    public async Task K10d_son_kullanici_surum_ekranini_acamaz()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var id = await YayindaMakaleAsync(agent, admin, $"Surum yetkisi {Ek()}");
        var surum = Surumler(id).Single();

        var r = await user.Client.GetAsync($"/Knowledge/Revision?id={id}&revisionId={surum.Id}");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Portal", r.Location());
    }

    // ───── K-11: faydalı / faydalı değil ─────────────────────────────────

    [Fact]
    public async Task K11_oy_bir_kez_verilir_degistirilebilir_ve_sayaclar_dogru_kalir()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var id = await YayindaMakaleAsync(agent, admin, $"Oylanacak makale {Ek()}");
        var userId = _f.UserIdOf(ServiceDeskFactory.User);

        int Oy() => _f.Query(db => db.KnowledgeArticleFeedbacks.AsNoTracking()
            .Count(f => f.ArticleId == id && f.UserId == userId));

        // 1) İlk oy: faydalı
        await user.PostFormAsync("/Knowledge/Feedback", "/Profile",
            ("id", id.ToString()), ("helpful", "true"));

        var makale = Makale(id);
        Assert.Equal(1, makale.HelpfulCount);
        Assert.Equal(0, makale.NotHelpfulCount);
        Assert.Equal(1, Oy());

        var html = await user.GetHtmlAsync($"/Knowledge/Details/{id}");
        Assert.Contains("Geri bildiriminiz alındı: makale faydalı.", html);

        // 2) Aynı oy tekrar: sayaç değişmez, ikinci satır yazılmaz
        await user.PostFormAsync("/Knowledge/Feedback", "/Profile",
            ("id", id.ToString()), ("helpful", "true"));

        makale = Makale(id);
        Assert.Equal(1, makale.HelpfulCount);
        Assert.Equal(0, makale.NotHelpfulCount);
        Assert.Equal(1, Oy());
        Assert.Contains("Geri bildiriminiz zaten kayıtlı.",
            await user.GetHtmlAsync($"/Knowledge/Details/{id}"));

        // 3) Oy değiştirme: fark iki sayaca birlikte uygulanır
        await user.PostFormAsync("/Knowledge/Feedback", "/Profile",
            ("id", id.ToString()), ("helpful", "false"));

        makale = Makale(id);
        Assert.Equal(0, makale.HelpfulCount);
        Assert.Equal(1, makale.NotHelpfulCount);
        Assert.Equal(1, Oy());   // kullanıcı başına tek satır

        html = await user.GetHtmlAsync($"/Knowledge/Details/{id}");
        Assert.Contains("makale faydalı değil", html);
        Assert.Contains("Oyunuz:", html);   // seçili oy ekranda yazılı

        // 4) İkinci kullanıcının oyu ayrı sayılır
        using var other = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.OtherUser);
        await other.PostFormAsync("/Knowledge/Feedback", "/Profile",
            ("id", id.ToString()), ("helpful", "false"));

        makale = Makale(id);
        Assert.Equal(0, makale.HelpfulCount);
        Assert.Equal(2, makale.NotHelpfulCount);
        Assert.Equal(2, _f.Query(db => db.KnowledgeArticleFeedbacks.AsNoTracking()
            .Count(f => f.ArticleId == id)));
    }

    [Fact]
    public async Task K11b_yayinda_olmayan_makaleye_oy_verilemez()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await MakaleKaydetAsync(agent, 0, $"Taslak oylanamaz {Ek()}", "Henuz onaylanmadi.");

        var r = await agent.PostFormAsync("/Knowledge/Feedback", "/Profile",
            ("id", id.ToString()), ("helpful", "true"));
        Assert.StartsWith("/Knowledge/Details", r.Location());

        Assert.Equal(0, _f.Query(db => db.KnowledgeArticleFeedbacks.AsNoTracking().Count(f => f.ArticleId == id)));
        Assert.Contains("Yalnızca yayındaki bir makaleye geri bildirim verilebilir.",
            await agent.GetHtmlAsync($"/Knowledge/Details/{id}"));
    }

    // ───── Makale önerisi (api/search/articles · article-suggest.js) ─────

    [Fact]
    public async Task K08c_makale_onerisi_yalnizca_yayindaki_makaleyi_onerir()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var ek = Ek();
        var yayinda = $"Toner degisimi {ek}";
        var taslak = $"Toner tedarik taslagi {ek}";

        var yayindaId = await YayindaMakaleAsync(agent, admin, yayinda);
        await MakaleKaydetAsync(agent, 0, taslak, "Henuz onaylanmadi: tedarik sureci.");

        // Son kullanıcı: yalnızca yayındaki makale önerilir
        var (status, body) = await user.GetJsonAsync("/api/search/articles?q=toner");
        Assert.Equal(HttpStatusCode.OK, status);

        var basliklar = body.GetProperty("items").EnumerateArray()
            .Select(x => x.GetProperty("title").GetString()).ToList();

        Assert.Contains(yayinda, basliklar);
        Assert.DoesNotContain(taslak, basliklar);

        // Öneri satırı makaleye GİDEN bağlantıyı taşır (article-suggest.js url alanı)
        var oneri = body.GetProperty("items").EnumerateArray()
            .First(x => x.GetProperty("title").GetString() == yayinda);
        Assert.Contains($"/Knowledge/Details/{yayindaId}", oneri.GetProperty("url").GetString());

        // Yazarın kendisi için de öneri ucu yalnızca YAYINDAKİNİ döndürür:
        // taslak bir çözüm olarak sunulamaz (kullanım yeri talep açma formu)
        var (_, agentBody) = await agent.GetJsonAsync("/api/search/articles?q=toner");
        Assert.DoesNotContain(taslak, agentBody.GetProperty("items").EnumerateArray()
            .Select(x => x.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task K08d_kisa_metinde_oneri_uretilmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        // Hata değil boş liste: istemci her tuşta çağırıyor (article-suggest.js)
        foreach (var q in new[] { "", "v", " " })
        {
            var (status, body) = await user.GetJsonAsync($"/api/search/articles?q={Uri.EscapeDataString(q)}");
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Empty(body.GetProperty("items").EnumerateArray());
        }
    }

    // Talebin çözüm makalesi: yalnızca yayındaki makale bağlanabilir
    [Fact]
    public async Task K08e_talep_yalnizca_yayindaki_makaleye_baglanir()
    {
        // Yönetici: seed talebi destek personelinin ekip kapsamı dışında
        // (TicketScope), yöneticinin ise hepsine erişimi var
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var taslakId = await MakaleKaydetAsync(agent, 0, $"Baglanamaz taslak {Ek()}", "Onaysiz cozum.");
        var talepId = _f.OtherUsersTicketId;

        var r = await admin.PostFormAsync("/Knowledge/LinkToTicket", "/Profile",
            ("ticketId", talepId.ToString()), ("articleId", taslakId.ToString()), ("rowVersion", ""));
        Assert.StartsWith("/Tickets/Details", r.Location());

        Assert.Null(_f.Query(db => db.Tickets.AsNoTracking()
            .Single(t => t.Id == talepId).ResolvedByArticleId));
        Assert.Contains("Yalnızca yayındaki bir makale talebin çözümü olarak gösterilebilir.",
            await admin.GetHtmlAsync($"/Tickets/Details/{talepId}"));
    }
}
