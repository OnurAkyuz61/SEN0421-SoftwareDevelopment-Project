using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Models;
using ServiceDesk.Services.Notifications;

namespace ServiceDesk.Tests.Integration;

// SDS-310 — DAHİLİ NOT SIZMIYOR (kritik kontrol, UAT D-07 / D-08)
//
// İç not destek ekibinin kendi arasında yazdığı nottur: talep sahibine
// hiçbir yoldan görünmemeli. "Hiçbir yol" burada tek tek sayılıyor çünkü
// sızıntı genelde unutulan bir ikinci yoldan olur: ekler listesi, popup
// parçası, JSON ucu, bildirim metni, e-posta gövdesi, arama sonucu.
//
// Not metni ve ekin dosya adı TEK SEFERLİK ve benzersiz üretilir; böylece
// "yanıtın içinde geçiyor mu" kontrolü yanlış pozitif vermez.
public class InternalNoteLeakTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public InternalNoteLeakTests(ServiceDeskFactory factory) => _f = factory;

    private sealed record Senaryo(int TicketId, string NotMetni, string EkAdi, int EkId);

    // Kullanıcı talep açar, destek personeli ek dosyalı bir iç not yazar.
    private async Task<Senaryo> KurAsync(TestBrowser user, TestBrowser agent)
    {
        var ek = Guid.NewGuid().ToString("N")[..8];
        var baslik = $"Ic not senaryosu {ek}";
        var notMetni = $"GIZLI-{ek} musteriye soylenmeyecek: lisans suresi dolmus, satin alma bekliyor.";
        var ekAdi = $"ic-not-eki-{ek}.png";

        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Yazilim acilmiyor."),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", "3"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var id = _f.Query(db => db.Tickets.Single(t => t.Title == baslik).Id);

        r = await agent.PostMultipartAsync($"/Tickets/AddComment/{id}", "/Profile",
            new[] { ("body", notMetni), ("isInternal", "true"), ("workMinutes", "30") },
            ("files", ekAdi, TestBrowser.PngBytes(1024), "image/png"));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        var yorum = _f.Query(db => db.TicketComments.Single(c => c.TicketId == id && c.IsInternal));
        Assert.Equal(30, yorum.WorkMinutes);
        var ekId = _f.Query(db => db.Attachments.Single(a => a.FileName == ekAdi).Id);

        return new Senaryo(id, notMetni, ekAdi, ekId);
    }

    // Metnin tamamı değil, benzersiz damgası aranır: Razor Türkçe karakterleri
    // kodladığı için GetHtmlAsync çözüyor, ham yanıtta ise damga yeter.
    private static string Damga(string notMetni) => notMetni.Split(' ')[0];   // "GIZLI-xxxxxxxx"

    // ───── (1) Destek ve yönetici notu GÖRÜR ─────────────────────────────

    [Fact]
    public async Task Destek_ve_yonetici_ic_notu_gorur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var s = await KurAsync(user, agent);

        foreach (var personel in new[] { agent, admin })
        {
            var html = await personel.GetHtmlAsync($"/Tickets/Details/{s.TicketId}");
            Assert.Contains(Damga(s.NotMetni), html);
            Assert.Contains("İç not", html);          // not açıkça işaretli
            Assert.Contains(s.EkAdi, html);
            Assert.Contains("30 dk", html);           // harcanan süre kayıtlı
        }

        Assert.Equal(30, _f.Query(db => db.Tickets.Single(t => t.Id == s.TicketId).WorkMinutesTotal));
    }

    // ───── (2) Talep sahibi notu HİÇBİR ekrandan görmez ──────────────────

    [Fact]
    public async Task Talep_sahibi_portal_detayinda_ic_notu_ve_ekini_gormez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var s = await KurAsync(user, agent);
        var damga = Damga(s.NotMetni);

        // Tam sayfa detay, popup parçası ve liste
        foreach (var yol in new[]
                 {
                     $"/Portal/Details/{s.TicketId}",
                     $"/Portal/DetailsPartial/{s.TicketId}",
                     "/Portal"
                 })
        {
            var html = await user.GetHtmlAsync(yol);
            Assert.DoesNotContain(damga, html);
            Assert.DoesNotContain("İç not", html);
            // Notun EKİ de "Ekler" listesinde görünmez: dosya adı da bilgidir
            Assert.DoesNotContain(s.EkAdi, html);
        }

        // Yazdırma: ayrı bir yazdırma görünümü yok, tarayıcı portal detayını
        // basar. Yukarıdaki kontrol o çıktıyı da kapsıyor; ek olarak sayfanın
        // yazdırmada gizlenmeyen gövdesinde de not yok.
        Assert.DoesNotContain(damga, await user.GetHtmlAsync($"/Portal/Details/{s.TicketId}"));
    }

    [Fact]
    public async Task Ic_notun_eki_dogrudan_adresten_indirilemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var s = await KurAsync(user, agent);

        foreach (var yol in new[] { $"/Attachments/Get/{s.EkId}", $"/Attachments/Get/{s.EkId}?download=true" })
        {
            var r = await user.Client.GetAsync(yol);
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            Assert.DoesNotContain(s.EkAdi, await r.Content.ReadAsStringAsync());
        }

        // Destek personeli aynı eki indirebiliyor (kural "gizle", "boz" değil)
        var personel = await agent.Client.GetAsync($"/Attachments/Get/{s.EkId}");
        Assert.Equal(HttpStatusCode.OK, personel.StatusCode);
    }

    [Fact]
    public async Task Portal_json_ucu_ic_not_tasimaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var s = await KurAsync(user, agent);

        var (status, _) = await user.GetJsonAsync("/api/portal/tickets?pageSize=100");
        Assert.Equal(HttpStatusCode.OK, status);

        var ham = await (await user.Client.GetAsync("/api/portal/tickets?pageSize=100")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(Damga(s.NotMetni), ham);
        Assert.DoesNotContain(s.EkAdi, ham);
    }

    [Fact]
    public async Task Global_arama_ic_notu_indekslemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var s = await KurAsync(user, agent);
        var damga = Damga(s.NotMetni);

        // Notun kendi damgasıyla arama: ne kullanıcıda ne destekte sonuç
        // dönmeli — yazışma hiç indekslenmiyor (bkz. SearchService).
        foreach (var tarayici in new[] { user, agent })
        {
            var r = await tarayici.Client.GetAsync($"/api/search?q={Uri.EscapeDataString(damga)}");
            var ham = await r.Content.ReadAsStringAsync();
            Assert.DoesNotContain(damga, ham);
        }
    }

    // ───── (3) Bildirim ve e-posta metinleri ─────────────────────────────

    [Fact]
    public async Task Ic_not_talep_sahibine_bildirim_uretmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var userId = _f.UserIdOf(ServiceDeskFactory.User);
        var s = await KurAsync(user, agent);

        // İç not için talep sahibine HİÇ bildirim kuyruğa girmez
        Assert.Empty(_f.Query(db => db.Notifications
            .Where(n => n.TicketId == s.TicketId && n.RecipientId == userId).ToList()));

        // Kullanıcıya görünen bir yanıt yazılınca bildirim gelir ama metninde
        // not yok (bildirim gövdesi yorumu taşımıyor)
        await agent.PostFormAsync($"/Tickets/AddComment/{s.TicketId}",
            ("body", "Satin alma sureci basladi, bilgilendirecegiz."), ("isInternal", "false"));

        var bildirimler = _f.Query(db => db.Notifications
            .Where(n => n.TicketId == s.TicketId && n.RecipientId == userId)
            .Select(n => n.Title + " | " + n.Message).ToList());
        Assert.NotEmpty(bildirimler);
        Assert.DoesNotContain(bildirimler, b => b.Contains(Damga(s.NotMetni)));
        Assert.DoesNotContain(bildirimler, b => b.Contains(s.EkAdi));
    }

    [Fact]
    public async Task Kullaniciya_giden_e_posta_govdesinde_ic_not_yok()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var s = await KurAsync(user, agent);

        // Yanıt + durum değişikliği: talep sahibine gidecek postalar kuyrukta
        await agent.PostFormAsync($"/Tickets/AddComment/{s.TicketId}",
            ("body", "Yeni lisans talep edildi."), ("isInternal", "false"));
        await agent.PostFormAsync($"/Tickets/ChangeStatus/{s.TicketId}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Lisans yenilendi."));

        // Kuyruk worker'ı testte kapalı; gönderimi elle tetikliyoruz
        _f.Email.Clear();
        using (var scope = _f.Services.CreateScope())
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
            await dispatcher.DeliverDueAsync();
        }

        var kullaniciyaGidenler = _f.Email.All
            .Where(m => m.To.Equals(ServiceDeskFactory.User.Email, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.NotEmpty(kullaniciyaGidenler);

        var damga = Damga(s.NotMetni);
        foreach (var mail in _f.Email.All)
        {
            var govde = WebUtility.HtmlDecode(mail.Subject + " " + mail.HtmlBody + " " + (mail.PlainText ?? ""));
            Assert.DoesNotContain(damga, govde);
            Assert.DoesNotContain(s.EkAdi, govde);
        }
    }

    // ───── (4) Kullanıcı iç not YAZAMAZ ──────────────────────────────────

    [Fact]
    public async Task Kullanici_isInternal_gonderse_de_notu_ic_not_olmaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var s = await KurAsync(user, agent);

        await user.PostFormAsync($"/Portal/AddComment/{s.TicketId}",
            ("body", "Kullanicinin yazdigi mesaj."), ("isInternal", "true"), ("workMinutes", "999"));

        var yorum = _f.Query(db => db.TicketComments
            .Single(c => c.TicketId == s.TicketId && c.Body == "Kullanicinin yazdigi mesaj."));
        Assert.False(yorum.IsInternal);
        Assert.Null(yorum.WorkMinutes);   // efor alanı portaldan gelmez
    }
}
