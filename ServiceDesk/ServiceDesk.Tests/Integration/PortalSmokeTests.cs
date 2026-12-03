using System.Net;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// SDS-309 — KULLANICI PORTALI SMOKE (User rolü)
//
// Portalın uçtan uca akışı gerçek form gönderimiyle koşulur: talep açma
// (zorunlu alan, varsayılan öncelik, ek dosya), yorum, yeniden açma, iptal
// isteği, memnuniyet anketi ve kendi talebi dışına erişememe.
//
// Her senaryo UAT tablosundaki bir satıra karşılık gelir (docs/test/uat-kabul-testi.md
// B bölümü, P-01…P-14); test adlarında satır numarası yazılı.
public class PortalSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public PortalSmokeTests(ServiceDeskFactory factory) => _f = factory;

    // ───── Yardımcılar ───────────────────────────────────────────────────

    // Portaldan talep açar ve Id'sini döner. Kategori 2 (Donanım) varsayılan
    // ekibi 1'dir; seed'deki destek personeli de o ekipte, yani talep
    // TicketScope kapsamında ona görünür.
    private async Task<int> TalepAcAsync(TestBrowser user, string baslik,
        string categoryId = "2", string? priority = "Medium", string type = "Incident")
    {
        var alanlar = new List<(string, string)>
        {
            ("Title", baslik),
            ("Description", "Smoke senaryosu icin olusturuldu."),
            ("Type", type),
            ("CategoryId", categoryId)
        };
        if (priority != null) alanlar.Add(("Priority", priority));

        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create", alanlar.ToArray());
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);
    }

    private Ticket Talep(int id) => _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id));

    // Veritabanını testin kurduğu duruma getirmek için (ör. anket penceresini
    // geçmişe çekmek). Arka plan işleri kapalı olduğu için başka kimse
    // araya girmez.
    private void Guncelle(int ticketId, Action<Ticket> degistir)
    {
        _f.Query(db =>
        {
            var t = db.Tickets.Single(x => x.Id == ticketId);
            degistir(t);
            db.SaveChanges();
            return 0;
        });
    }

    private static string Baslik(string ad) => $"{ad} {Guid.NewGuid().ToString("N")[..6]}";

    // ───── P-01: zorunlu alan doğrulamaları ──────────────────────────────

    [Fact]
    public async Task P01_zorunlu_alanlar_bos_gonderilince_talep_olusmaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var oncekiAdet = _f.Query(db => db.Tickets.Count());

        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", ""), ("Description", ""), ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", ""));

        // Yönlendirme YOK: form hatalarıyla yeniden gösterilir
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        // Hatalar TÜRKÇE: alan adı zaten [Display] ile Türkçeydi ama .NET'in
        // varsayılan metinleri İngilizce geliyordu (bkz. TurkishValidation)
        Assert.Contains("Konu alanı zorunludur", html);       // etiket "Konu"
        Assert.Contains("Açıklama alanı zorunludur", html);
        Assert.Contains("Bu alan boş bırakılamaz", html);          // kategori seçilmedi

        // Sayfada İngilizce doğrulama metni kalmadı (istemci tarafı
        // data-val-* mesajları da aynı attribute'lardan üretiliyor)
        foreach (var ingilizce in new[] { "field is required", "The value '", "must be a string" })
            Assert.DoesNotContain(ingilizce, html);

        Assert.Equal(oncekiAdet, _f.Query(db => db.Tickets.Count()));
    }

    // ───── P-02: talep numarası ──────────────────────────────────────────

    [Fact]
    public async Task P02_talep_acilir_ve_numarasi_kullaniciya_gosterilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = Baslik("Yazici cikti vermiyor");

        var id = await TalepAcAsync(user, baslik);
        var talep = Talep(id);

        Assert.Equal(TicketStatus.New, talep.Status);
        Assert.Equal(_f.UserIdOf(ServiceDeskFactory.User), talep.RequesterId);
        Assert.Equal($"INC-{AppTime.ToLocal(talep.CreatedAt):yyyy}-{id:D5}", talep.Number);
        Assert.NotNull(talep.SlaPolicyId);

        // Numara kullanıcıya YAZILI olarak dönüyor (TempData → _Alerts)
        var detay = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.Contains($"Talep numaranız: {talep.Number}", detay);
    }

    // ───── P-03: kategori / hizmet varsayılan önceliği ───────────────────

    // Varsayılan öncelik yalnızca ekrandaki JavaScript'te değil, SUNUCUDA da
    // uygulanmalı: form öncelik alanını taşımadığında (JS kapalı, mobil
    // istemci, kurcalanmış form) katalogdaki varsayılan geçerli olur.
    [Fact]
    public async Task P03_kategorinin_varsayilan_onceligi_sunucuda_uygulanir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        // Yönetici "Yazılım" kategorisinin varsayılan önceliğini Kritik yapar
        var r = await admin.PostFormAsync("/Catalog/SaveCategory", "/Catalog",
            ("id", "3"), ("name", "Yazılım"), ("parentId", ""), ("defaultTeamId", "1"),
            ("defaultPriority", "Critical"), ("sortOrder", "20"), ("isActive", "true"));
        Assert.Equal("/Catalog", r.Location());
        Assert.Equal(Priority.Critical, _f.Query(db => db.Categories.Single(c => c.Id == 3).DefaultPriority));

        // Kullanıcı öncelik alanını HİÇ göndermiyor
        var baslik = Baslik("Varsayilan oncelik");
        var id = await TalepAcAsync(user, baslik, categoryId: "3", priority: null);

        var talep = Talep(id);
        Assert.Equal(Priority.Critical, talep.Priority);
        // Kritik politika 7x24 ve 4 saat: hedef buna göre kuruldu
        Assert.Equal(1, talep.SlaPolicyId);
        Assert.Equal(talep.CreatedAt.AddHours(4), talep.SlaDueAt);
    }

    [Fact]
    public async Task P03b_kullanicinin_sectigi_oncelik_varsayilani_ezer()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        await admin.PostFormAsync("/Catalog/SaveCategory", "/Catalog",
            ("id", "6"), ("name", "E-posta"), ("parentId", ""), ("defaultTeamId", "1"),
            ("defaultPriority", "Critical"), ("sortOrder", "50"), ("isActive", "true"));

        var baslik = Baslik("Elle secilen oncelik");
        var id = await TalepAcAsync(user, baslik, categoryId: "6", priority: "Low");

        Assert.Equal(Priority.Low, Talep(id).Priority);
    }

    // Hizmet öğesinin varsayılanı kategorininkinden önce gelir
    [Fact]
    public async Task P03c_hizmet_ogesinin_varsayilani_kategoriyi_gecer()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        // Kategori 5 → Düşük, üzerindeki hizmet (ACC-VPN, Id 3) → Yüksek
        await admin.PostFormAsync("/Catalog/SaveCategory", "/Catalog",
            ("id", "5"), ("name", "Hesap / Erişim"), ("parentId", ""), ("defaultTeamId", "2"),
            ("defaultPriority", "Low"), ("sortOrder", "40"), ("isActive", "true"));
        await admin.PostFormAsync("/Catalog/SaveServiceItem", "/Catalog",
            ("id", "3"), ("name", "VPN erişimi"), ("code", "ACC-VPN"), ("description", ""),
            ("categoryId", "5"), ("defaultTeamId", ""), ("defaultPriority", "High"),
            ("defaultType", "Change"), ("sortOrder", "10"), ("isActive", "true"));

        var baslik = Baslik("Hizmet varsayilani");
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "VPN erisimi istiyorum."), ("ServiceItemId", "3"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var talep = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik));
        Assert.Equal(Priority.High, talep.Priority);
        Assert.Equal(5, talep.CategoryId);        // kategori hizmetten geldi
        Assert.Equal(TicketType.Change, talep.Type);
    }

    // ───── P-04 / P-05 / P-06: ek dosya ──────────────────────────────────

    [Fact]
    public async Task P04_ek_dosya_talepla_birlikte_yuklenir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = Baslik("Ekli talep");

        var r = await user.PostMultipartAsync("/Portal/Create", "/Portal/Create",
            new[] { ("Title", baslik), ("Description", "Ekran goruntusu ektedir."),
                    ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", "2") },
            ("files", "ekran.png", TestBrowser.PngBytes(2048), "image/png"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var id = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);
        var ekler = _f.Query(db => db.Attachments.AsNoTracking().Where(a => a.TicketId == id).ToList());
        Assert.Single(ekler);
        Assert.Equal("ekran.png", ekler[0].FileName);
        Assert.Equal(_f.UserIdOf(ServiceDeskFactory.User), ekler[0].UploadedById);

        // Ekranda da listelenir
        Assert.Contains("ekran.png", await user.GetHtmlAsync($"/Portal/Details/{id}"));
    }

    [Fact]
    public async Task P05_uzantisi_degistirilmis_calistirilabilir_dosya_reddedilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = Baslik("Sahte png");
        var oncekiAdet = _f.Query(db => db.Tickets.Count());

        // .png uzantılı ama içeriği MZ (Windows çalıştırılabilir) olan dosya
        var exe = new byte[512];
        exe[0] = 0x4D; exe[1] = 0x5A;

        var r = await user.PostMultipartAsync("/Portal/Create", "/Portal/Create",
            new[] { ("Title", baslik), ("Description", "Deneme"),
                    ("Type", "Incident"), ("Priority", "Low"), ("CategoryId", "2") },
            ("files", "zararli.png", exe, "image/png"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);   // form yeniden gösterildi
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("zararli.png", html);
        Assert.Contains("içeriği", html);                // "... dosyanın içeriği uzantısıyla uyuşmuyor"
        Assert.Equal(oncekiAdet, _f.Query(db => db.Tickets.Count()));
    }

    [Fact]
    public async Task P06_boyut_sinirini_asan_dosya_sinir_soylenerek_reddedilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = Baslik("Buyuk dosya");
        var oncekiAdet = _f.Query(db => db.Tickets.Count());

        // Talep eki sınırı 10 MB (Uploads:TicketMaxBytes)
        var r = await user.PostMultipartAsync("/Portal/Create", "/Portal/Create",
            new[] { ("Title", baslik), ("Description", "Deneme"),
                    ("Type", "Incident"), ("Priority", "Low"), ("CategoryId", "2") },
            ("files", "buyuk.png", TestBrowser.PngBytes(11 * 1024 * 1024), "image/png"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("buyuk.png", html);
        Assert.Contains("10 MB", html);                  // sınır sayıyla söylendi
        Assert.Equal(oncekiAdet, _f.Query(db => db.Tickets.Count()));
    }

    // ───── P-07: yorum ───────────────────────────────────────────────────

    [Fact]
    public async Task P07_kullanici_yorum_ekler_destek_bildirim_alir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, Baslik("Yorumlu talep"));

        var r = await user.PostFormAsync($"/Portal/AddComment/{id}",
            ("body", "Sorun devam ediyor, bir gelisme var mi?"));
        Assert.Equal($"/Portal/Details/{id}", r.Location());

        var yorum = _f.Query(db => db.TicketComments.AsNoTracking().Single(c => c.TicketId == id));
        Assert.False(yorum.IsInternal);                  // kullanıcı iç not yazamaz
        Assert.Equal("Sorun devam ediyor, bir gelisme var mi?", yorum.Body);

        // Atanmamış talepte destek ekibine (Agent rolü) bildirim düşer
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        Assert.True(_f.Query(db => db.Notifications.Any(n =>
            n.TicketId == id && n.RecipientId == agentId && n.Type == NotificationType.NewComment)));
    }

    [Fact]
    public async Task P07b_kullanici_bekleyen_talebe_yazinca_talep_islem_alinir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Bilgi bekleniyor"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "WaitingForCustomer"));
        Assert.Equal(TicketStatus.WaitingForCustomer, Talep(id).Status);
        Assert.NotNull(Talep(id).SlaPausedAt);

        await user.PostFormAsync($"/Portal/AddComment/{id}", ("body", "Istenen bilgi: oda 214."));

        var talep = Talep(id);
        Assert.Equal(TicketStatus.InProgress, talep.Status);
        Assert.Null(talep.SlaPausedAt);                  // sayaç yeniden işliyor
    }

    // ───── P-09: yeniden açma ────────────────────────────────────────────

    [Fact]
    public async Task P09_cozulen_talep_gerekce_ile_yeniden_acilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Yeniden acilacak"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Kuyruk temizlendi."));
        var cozulmus = Talep(id);
        Assert.NotNull(cozulmus.SurveyInvitedAt);
        var hedef = cozulmus.SlaDueAt;

        // Gerekçe 5 karakterden kısaysa reddedilir
        await user.PostFormAsync($"/Portal/Reopen/{id}", ("reason", "yok"));
        Assert.Equal(TicketStatus.Resolved, Talep(id).Status);

        await user.PostFormAsync($"/Portal/Reopen/{id}", ("reason", "Sorun bugun tekrar yasandi."));

        var talep = Talep(id);
        Assert.Equal(TicketStatus.InProgress, talep.Status);
        Assert.Equal(1, talep.ReopenCount);
        Assert.Null(talep.ResolvedAt);
        Assert.Null(talep.ResolutionCode);               // bir sonraki çözümde yeniden sorulur
        Assert.Null(talep.SurveyInvitedAt);              // anket penceresi kapandı
        // SLA hedefi SIFIRLANMAZ: gecikme denetim izinde kalır (bilinçli kural)
        Assert.Equal(hedef, talep.SlaDueAt);

        // Gerekçe yazışmaya düştü
        Assert.True(_f.Query(db => db.TicketComments.Any(c =>
            c.TicketId == id && !c.IsInternal && c.Body.Contains("Sorun bugun tekrar yasandi"))));
    }

    [Fact]
    public async Task P09b_kapanmis_talep_kullanici_tarafindan_yeniden_acilamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Kapanmis talep"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Closed"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));
        Assert.Equal(TicketStatus.Closed, Talep(id).Status);

        await user.PostFormAsync($"/Portal/Reopen/{id}", ("reason", "Yine ayni sorun yasaniyor."));

        Assert.Equal(TicketStatus.Closed, Talep(id).Status);
        Assert.Equal(0, Talep(id).ReopenCount);
    }

    [Fact]
    public async Task P09c_yeniden_acma_sayisi_sinirsiz_ama_her_turu_sayilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Uc kez acilan"));

        for (var tur = 1; tur <= 3; tur++)
        {
            await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
                ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", $"{tur}. cozum."));
            await user.PostFormAsync($"/Portal/Reopen/{id}", ("reason", $"{tur}. kez tekrar etti."));
            Assert.Equal(TicketStatus.InProgress, Talep(id).Status);
        }

        Assert.Equal(3, Talep(id).ReopenCount);
    }

    // ───── P-10: iptal isteği ────────────────────────────────────────────

    [Fact]
    public async Task P10_iptal_istegi_destege_duser_kullanici_talebi_kapatamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, Baslik("Iptal istenecek"));

        // Kullanıcı yönetim tarafındaki durum değiştirmeye erişemez
        var dogrudan = await user.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "Closed"));
        Assert.NotEqual(HttpStatusCode.OK, dogrudan.StatusCode);
        Assert.Equal(TicketStatus.New, Talep(id).Status);

        var r = await user.PostFormAsync($"/Portal/RequestCancel/{id}", ("reason", "Cihaz degistirildi."));
        Assert.Equal($"/Portal/Details/{id}", r.Location());

        var talep = Talep(id);
        Assert.NotNull(talep.CancelRequestedAt);
        Assert.Equal("Cihaz degistirildi.", talep.CancelReason);
        Assert.Equal(TicketStatus.New, talep.Status);     // kullanıcı kapatmadı

        // İkinci istek engellenir
        await user.PostFormAsync($"/Portal/RequestCancel/{id}", ("reason", "Yine iptal."));
        Assert.Equal("Cihaz degistirildi.", Talep(id).CancelReason);

        // Destek karar verince talep kapanır
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        await agent.PostFormAsync($"/Tickets/DecideCancel/{id}", ("approve", "true"), ("note", "Onaylandi."));

        var kapali = Talep(id);
        Assert.Equal(TicketStatus.Closed, kapali.Status);
        Assert.Equal(ResolutionCode.Cancelled, kapali.ResolutionCode);
        Assert.Null(kapali.CancelRequestedAt);
    }

    // ───── P-11 / P-12 / P-13: memnuniyet anketi ─────────────────────────

    [Fact]
    public async Task P11_anket_cozulen_talepte_cikar_ve_bir_kez_doldurulur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Anketli talep"));

        // Çözülmeden anket yok
        var acikken = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.DoesNotContain("Hizmeti değerlendirin", acikken);
        await user.PostFormAsync($"/Portal/Feedback/{id}", ("q1", "5"), ("q2", "5"), ("q3", "5"));
        Assert.False(_f.Query(db => db.SurveyResponses.Any(s => s.TicketId == id)));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));

        // Çözülünce form çıkar
        Assert.Contains("Hizmeti değerlendirin", await user.GetHtmlAsync($"/Portal/Details/{id}"));

        // Eksik puanla gönderim kaydedilmez
        await user.PostFormAsync($"/Portal/Feedback/{id}", ("q1", "5"), ("q2", "4"));
        Assert.False(_f.Query(db => db.SurveyResponses.Any(s => s.TicketId == id)));

        await user.PostFormAsync($"/Portal/Feedback/{id}",
            ("q1", "5"), ("q2", "4"), ("q3", "5"), ("comment", "Tesekkurler."));
        Assert.Equal(3, _f.Query(db => db.SurveyResponses
            .Include(s => s.Answers).Single(s => s.TicketId == id).Answers.Count));

        // İkinci kez doldurulamaz
        await user.PostFormAsync($"/Portal/Feedback/{id}", ("q1", "1"), ("q2", "1"), ("q3", "1"));
        Assert.Single(_f.Query(db => db.SurveyResponses.Where(s => s.TicketId == id).ToList()));
        var ortalama = _f.Query(db => db.SurveyResponses
            .Include(s => s.Answers).Single(s => s.TicketId == id).Answers.Average(a => a.Score));
        Assert.True(ortalama > 4, "ilk gönderimin puanları korunmalı");

        // Form da artık görünmüyor, yerine kendi puanı duruyor
        var sonra = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.DoesNotContain("Hizmeti değerlendirin", sonra);
        Assert.Contains("Değerlendirmeniz", sonra);
    }

    [Fact]
    public async Task P13_suresi_dolan_anket_hem_ekranda_hem_sunucuda_reddedilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Suresi dolan anket"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));

        // Davet 15 gün öncesine çekilir (Survey:ExpiresAfterDays = 14)
        Guncelle(id, t => t.SurveyInvitedAt = DateTime.UtcNow.AddDays(-15));

        var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.Contains("Anket süresi doldu", html);
        Assert.DoesNotContain("Hizmeti değerlendirin", html);

        // Açık duran sekmeden gelen POST da reddedilir
        await user.PostFormAsync($"/Portal/Feedback/{id}", ("q1", "5"), ("q2", "5"), ("q3", "5"));
        Assert.False(_f.Query(db => db.SurveyResponses.Any(s => s.TicketId == id)));
    }

    // ───── P-14: kapsam (TicketScope / RequesterId) ──────────────────────

    [Fact]
    public async Task P14_kullanici_yalnizca_kendi_taleplerini_gorur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var other = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.OtherUser);

        var benimBaslik = Baslik("Benim talebim");
        var benim = await TalepAcAsync(user, benimBaslik);
        var baskasinin = _f.OtherUsersTicketId;
        var baskaBaslik = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == baskasinin).Title);

        // Liste yalnızca kendi taleplerini içerir
        var liste = await user.GetHtmlAsync("/Portal");
        Assert.Contains(benimBaslik, liste);
        Assert.DoesNotContain(baskaBaslik, liste);

        // Başkasının id'si elle yazılırsa: 404, içerik sızmaz
        foreach (var yol in new[] { $"/Portal/Details/{baskasinin}", $"/Portal/DetailsPartial/{baskasinin}" })
        {
            var r = await user.Client.GetAsync(yol);
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            Assert.DoesNotContain(baskaBaslik, WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        }

        // JSON ucu da aynı kapsamı uygular
        var (status, body) = await user.GetJsonAsync("/api/portal/tickets?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, status);
        var basliklar = body.GetProperty("items").EnumerateArray()
            .Select(x => x.GetProperty("title").GetString()).ToList();
        Assert.Contains(benimBaslik, basliklar);
        Assert.DoesNotContain(baskaBaslik, basliklar);

        // Yazma uçları da kapsam dışına çıkamaz
        foreach (var yol in new[] { "AddComment", "Reopen", "RequestCancel", "Feedback" })
        {
            var r = await user.PostFormAsync($"/Portal/{yol}/{baskasinin}",
                ("body", "deneme"), ("reason", "deneme nedeni"), ("q1", "1"), ("q2", "1"), ("q3", "1"));
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        }
        Assert.Equal(TicketStatus.New, Talep(baskasinin).Status);
        Assert.Empty(_f.Query(db => db.TicketComments.Where(c => c.TicketId == baskasinin).ToList()));

        // Sahibi kendi talebini görmeye devam ediyor
        Assert.Contains(baskaBaslik, await other.GetHtmlAsync($"/Portal/Details/{baskasinin}"));
    }
}
