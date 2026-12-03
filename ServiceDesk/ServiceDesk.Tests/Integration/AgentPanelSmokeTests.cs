using System.Net;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// SDS-310 — DESTEK PANELİ SMOKE (Agent rolü)
//
// Atama, "ben alıyorum", durum geçişleri ve kapanış kuralı yönetim
// ekranından (/Tickets) gerçek form gönderimiyle koşulur. Dahili notun
// sızmaması kritik kontrol olduğu için ayrı dosyada: InternalNoteLeakTests.
//
// UAT tablosu: docs/test/uat-kabul-testi.md C bölümü (D-01…D-06).
public class AgentPanelSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public AgentPanelSmokeTests(ServiceDeskFactory factory) => _f = factory;

    private static string Baslik(string ad) => $"{ad} {Guid.NewGuid().ToString("N")[..6]}";

    // Kategori 2 → varsayılan ekip 1; seed'deki Agent de o ekipte olduğu için
    // talep TicketScope kapsamında ona görünür.
    private async Task<int> TalepAcAsync(TestBrowser user, string baslik,
        string type = "Incident", string categoryId = "2")
    {
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Destek paneli senaryosu."),
            ("Type", type), ("Priority", "Medium"), ("CategoryId", categoryId));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);
    }

    private Ticket Talep(int id) => _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id));

    private void Guncelle(int ticketId, Action<Ticket> degistir) => _f.Query(db =>
    {
        var t = db.Tickets.Single(x => x.Id == ticketId);
        degistir(t);
        db.SaveChanges();
        return 0;
    });

    private List<string> GecmisAlanlari(int id) =>
        _f.Query(db => db.TicketHistories.Where(h => h.TicketId == id).Select(h => h.Field).ToList());

    // ───── D-01: "Ben alıyorum" ──────────────────────────────────────────

    [Fact]
    public async Task D01_ben_aliyorum_talebi_ustlenir_ve_gecmise_yazar()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Ustlenilecek talep"));

        // Atanmamışken düğme ekranda duruyor
        var once = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("Ben alıyorum", once);

        var r = await agent.PostFormAsync($"/Tickets/Claim/{id}");
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        Assert.Equal(agentId, Talep(id).AssigneeId);
        Assert.Contains("Atanan", GecmisAlanlari(id));

        // Atandıktan sonra düğme ekranda YOK
        var sonra = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.DoesNotContain("Ben alıyorum", sonra);
        Assert.Contains("Talebi üstlendiniz", sonra);
    }

    [Fact]
    public async Task D01b_zaten_atanmis_talepte_ustlenme_reddedilir_ve_atama_korunur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var adminId = _f.UserIdOf(ServiceDeskFactory.Admin);
        var id = await TalepAcAsync(user, Baslik("Zaten atanmis talep"));

        // Yönetici talebi kendine alır
        await admin.PostFormAsync($"/Tickets/Assign/{id}", ("assigneeId", adminId.ToString()));
        Assert.Equal(adminId, Talep(id).AssigneeId);

        // Destek personeli "ben alıyorum" dener: atama EZİLMEZ, Türkçe uyarı çıkar
        await agent.PostFormAsync($"/Tickets/Claim/{id}");

        Assert.Equal(adminId, Talep(id).AssigneeId);
        Assert.Contains("başka biri tarafından üstlenildi", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    [Fact]
    public async Task D01c_cozulmus_talep_ustlenilemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Cozulmus talep"));

        // Atamayı kaldırıp çöz: "üstlenilemez" kuralı atamadan bağımsız
        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));
        Guncelle(id, t => t.AssigneeId = null);

        await agent.PostFormAsync($"/Tickets/Claim/{id}");

        Assert.Null(Talep(id).AssigneeId);
        Assert.Contains("Çözülmüş veya kapanmış talep üstlenilemez",
            await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    // ───── D-02: atama ───────────────────────────────────────────────────

    [Fact]
    public async Task D02_talep_baska_personele_atanir_ve_bildirim_gider()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var adminId = _f.UserIdOf(ServiceDeskFactory.Admin);
        var id = await TalepAcAsync(user, Baslik("Atanacak talep"));

        var r = await agent.PostFormAsync($"/Tickets/Assign/{id}", ("assigneeId", adminId.ToString()));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        Assert.Equal(adminId, Talep(id).AssigneeId);
        Assert.Contains("Atanan", GecmisAlanlari(id));
        Assert.True(_f.Query(db => db.Notifications.Any(n =>
            n.TicketId == id && n.RecipientId == adminId && n.Type == NotificationType.Assigned)));

        // Atama kaldırılabilir
        await agent.PostFormAsync($"/Tickets/Assign/{id}", ("assigneeId", ""));
        Assert.Null(Talep(id).AssigneeId);
    }

    [Fact]
    public async Task D02b_son_kullaniciya_talep_atanamaz()
    {
        using var portalUser = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var userId = _f.UserIdOf(ServiceDeskFactory.User);
        var id = await TalepAcAsync(portalUser, Baslik("Yanlis atama"));

        var r = await agent.PostFormAsync($"/Tickets/Assign/{id}", ("assigneeId", userId.ToString()));
        Assert.Equal($"/Tickets/Assign/{id}", r.Location());

        Assert.Null(Talep(id).AssigneeId);
        Assert.Contains("Seçilen kişi bu talebe atanamaz", await agent.GetHtmlAsync($"/Tickets/Assign/{id}"));
    }

    // ───── D-03: izinli durum geçişi ─────────────────────────────────────

    [Fact]
    public async Task D03_durum_degisikligi_uygulanir_ve_gecmise_yazar()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Durum degisecek"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "InProgress"));

        var talep = Talep(id);
        Assert.Equal(TicketStatus.InProgress, talep.Status);
        // Atanmamış talebi işleme alan kişi talebi üstlenir
        Assert.Equal(agentId, talep.AssigneeId);
        Assert.Contains("Durum", GecmisAlanlari(id));
    }

    // ───── D-04: izin verilmeyen geçişler ────────────────────────────────

    // Ekranda yalnızca TicketWorkflow'un izin verdiği adımlar düğme olarak
    // çıkar. Düğme kümesi duruma göre daralıyor mu?
    [Fact]
    public async Task D04_ekranda_yalnizca_siradaki_gecisler_dugme_olarak_cikar()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Dugme kumesi"));

        // Yeni: İşleme al / Müşteri bekleniyor / Çözüldü — "Kapat" YOK
        var yeni = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("value=\"InProgress\"", yeni);
        Assert.Contains("value=\"WaitingForCustomer\"", yeni);
        Assert.Contains("value=\"Resolved\"", yeni);
        Assert.DoesNotContain("value=\"Closed\"", yeni);

        // Çözüldü: Kapat / Yeniden aç — "Müşteri bekleniyor" YOK
        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));
        var cozuldu = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("value=\"Closed\"", cozuldu);
        Assert.Contains("value=\"InProgress\"", cozuldu);
        Assert.DoesNotContain("value=\"WaitingForCustomer\"", cozuldu);
    }

    // Ekran düğmeyi göstermese de adres doğrudan POST edilebilir: asıl engel
    // sunucuda ve mesaj Türkçe.
    [Fact]
    public async Task D04b_cozulmus_talep_musteri_beklemeye_alinamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Beklemeye alinamaz"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "WaitingForCustomer"));

        Assert.Equal(TicketStatus.Resolved, Talep(id).Status);
        Assert.Contains("Çözülmüş veya kapanmış talep müşteri beklemeye alınamaz",
            await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    [Fact]
    public async Task D04c_onaylanmayan_degisiklik_talebi_isleme_alinamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Onaysiz degisiklik"), type: "Change");
        Assert.Equal(ApprovalStatus.Pending, Talep(id).ApprovalStatus);

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "InProgress"));

        Assert.Equal(TicketStatus.New, Talep(id).Status);
        Assert.Contains("Bu değişiklik talebi onaylanmadan işleme alınamaz",
            await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    [Fact]
    public async Task D04d_reddedilen_degisiklik_talebi_yeniden_acilamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Reddedilen degisiklik"), type: "Change");

        // Onay akışının kendisi D-15'in konusu; burada yalnızca red SONRASI
        // durum geçişi kuralı deneniyor.
        Guncelle(id, t => { t.ApprovalStatus = ApprovalStatus.Rejected; t.ApprovalNote = "Bütçe yok."; });

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "InProgress"));

        Assert.Equal(TicketStatus.New, Talep(id).Status);
        Assert.Contains("Reddedilmiş bir değişiklik talebi yeniden açılamaz",
            await agent.GetHtmlAsync($"/Tickets/Details/{id}"));

        // Ekranda da yalnızca "Kapat" kalır
        var html = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("value=\"Closed\"", html);
        Assert.DoesNotContain("value=\"Resolved\"", html);
    }

    // ───── D-05: kapanışta çözüm kodu + kök neden zorunlu ────────────────

    [Theory]
    [InlineData("Resolved")]
    [InlineData("Closed")]
    public async Task D05_cozum_kodu_olmadan_kapanis_kaydedilmez(string hedef)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik($"Kodsuz kapanis {hedef}"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", hedef));

        Assert.Equal(TicketStatus.New, Talep(id).Status);
        Assert.Null(Talep(id).ResolutionCode);
        Assert.Contains("Talebi kapatmak için çözüm kodu seçin",
            await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    [Fact]
    public async Task D05b_cozum_kodu_var_kok_neden_bos_ise_kaydedilmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Kok neden bos"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "   "));

        Assert.Equal(TicketStatus.New, Talep(id).Status);
        Assert.Contains("kök neden / çözüm açıklaması yazın",
            await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    [Fact]
    public async Task D05c_cok_uzun_kok_neden_reddedilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Uzun kok neden"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", new string('a', 1001)));

        Assert.Equal(TicketStatus.New, Talep(id).Status);
        Assert.Contains("en fazla 1000 karakter", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    // ───── D-06: kapanış ─────────────────────────────────────────────────

    [Fact]
    public async Task D06_cozum_kodu_ile_kapanis_tarihleri_doldurur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Kapanacak talep"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Workaround"), ("rootCause", "Gecici cozum uygulandi."));

        var cozuldu = Talep(id);
        Assert.Equal(TicketStatus.Resolved, cozuldu.Status);
        Assert.NotNull(cozuldu.ResolvedAt);
        Assert.Null(cozuldu.ClosedAt);
        Assert.Equal(ResolutionCode.Workaround, cozuldu.ResolutionCode);

        // Çözülmüş talebi kapatırken kod yeniden istenmez
        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "Closed"));

        var kapandi = Talep(id);
        Assert.Equal(TicketStatus.Closed, kapandi.Status);
        Assert.NotNull(kapandi.ClosedAt);
        Assert.Equal(ResolutionCode.Workaround, kapandi.ResolutionCode);
        // Anket daveti çözümle açıldı, kapanış onu ileri kaydırmadı
        Assert.Equal(cozuldu.SurveyInvitedAt, kapandi.SurveyInvitedAt);
    }

    [Fact]
    public async Task D06b_kapanmis_talebe_mesaj_yazilamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Kapandi yazisma"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Closed"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));

        await agent.PostFormAsync($"/Tickets/AddComment/{id}", ("body", "Bir not daha."), ("isInternal", "false"));
        await user.PostFormAsync($"/Portal/AddComment/{id}", ("body", "Ben de yazayim."));

        Assert.Empty(_f.Query(db => db.TicketComments.Where(c => c.TicketId == id).ToList()));
        Assert.Contains("Kapanmış talebe mesaj yazılamaz", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }
}
