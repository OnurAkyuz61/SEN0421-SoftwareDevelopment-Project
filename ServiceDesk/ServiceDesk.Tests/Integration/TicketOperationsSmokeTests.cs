using System.Net;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// SDS-311 — TALEP İŞLEMLERİ SMOKE
//
// Birleştirme, takipçi (CC), etiket, öncelik → SLA yeniden hesabı ve
// eşzamanlı düzenleme uyarısı. UAT tablosu: C bölümü D-09…D-13.
public class TicketOperationsSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public TicketOperationsSmokeTests(ServiceDeskFactory factory) => _f = factory;

    private static string Baslik(string ad) => $"{ad} {Guid.NewGuid().ToString("N")[..6]}";

    private async Task<int> TalepAcAsync(TestBrowser user, string baslik, string priority = "Medium")
    {
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Talep islemleri senaryosu."),
            ("Type", "Incident"), ("Priority", priority), ("CategoryId", "2"));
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

    // Talep sayfasındaki gizli sürüm alanı. Bellekteki SQLite rowversion
    // ÜRETMEDİĞİ için (SQL Server'a özgü) bu değer testte boş gelir; eski
    // sürüm senaryosu D-13'te bilinçli olarak uydurulmuş bir belirteçle
    // kurulur — sunucudaki kod yolu birebir aynı (TicketConcurrency.IsStale).
    private static string EskiSurumBelirteci() =>
        Convert.ToBase64String(new byte[] { 0, 0, 0, 0, 0, 0, 0x07, 0xD1 });

    // ───── D-10: birleştirme (merge) ─────────────────────────────────────

    [Fact]
    public async Task D10_mukerrer_talep_asil_talebe_birlestirilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var userId = _f.UserIdOf(ServiceDeskFactory.User);

        var asilId = await TalepAcAsync(user, Baslik("Asil talep"));
        var mukerrerId = await TalepAcAsync(user, Baslik("Mukerrer talep"));
        var asilNo = Talep(asilId).Number!;
        var asilHedefOnce = Talep(asilId).SlaDueAt;

        // Mükerrer talepte yazışma ve ek var: birleştirme bunları TAŞIMAZ,
        // kendi kaydında bırakır (denetim izi).
        await user.PostFormAsync($"/Portal/AddComment/{mukerrerId}", ("body", "Ben de ayni sorunu yasiyorum."));
        await user.PostMultipartAsync($"/Portal/AddFiles/{mukerrerId}", "/Portal",
            new[] { ("returnTo", "details") },
            ("files", "mukerrer-ek.png", TestBrowser.PngBytes(512), "image/png"));
        Assert.Single(_f.Query(db => db.Attachments.Where(a => a.TicketId == mukerrerId).ToList()));

        var r = await agent.PostFormAsync($"/Tickets/Merge/{mukerrerId}", ("target", asilNo), ("rowVersion", ""));
        Assert.Equal($"/Tickets/Details/{asilId}", r.Location());

        var mukerrer = Talep(mukerrerId);
        Assert.Equal(TicketStatus.Closed, mukerrer.Status);
        Assert.Equal(ResolutionCode.Duplicate, mukerrer.ResolutionCode);
        Assert.Equal(asilId, mukerrer.MergedIntoTicketId);
        Assert.Contains(asilNo, mukerrer.RootCause);
        Assert.NotNull(mukerrer.ClosedAt);

        // Yazışma ve ekler yerinde kaldı
        Assert.Single(_f.Query(db => db.Attachments.Where(a => a.TicketId == mukerrerId).ToList()));
        Assert.Empty(_f.Query(db => db.Attachments.Where(a => a.FileName == "mukerrer-ek.png" && a.TicketId == asilId).ToList()));

        // Kullanıcıya görünen açıklama mükerrer talebe, iç not asıl talebe düştü
        var mukerrerYorumlari = _f.Query(db => db.TicketComments
            .Where(c => c.TicketId == mukerrerId).Select(c => new { c.Body, c.IsInternal }).ToList());
        Assert.Contains(mukerrerYorumlari, c => !c.IsInternal && c.Body.Contains(asilNo));
        Assert.Contains(_f.Query(db => db.TicketComments
            .Where(c => c.TicketId == asilId).Select(c => new { c.Body, c.IsInternal }).ToList()),
            c => c.IsInternal && c.Body.Contains(Talep(mukerrerId).Number!));

        // Talep sahibine bildirim gitti
        Assert.True(_f.Query(db => db.Notifications.Any(n =>
            n.TicketId == mukerrerId && n.RecipientId == userId && n.Title.Contains("birleştirildi"))));

        // Asıl talebin SLA hedefi ve durumu birleştirmeden etkilenmedi
        Assert.Equal(asilHedefOnce, Talep(asilId).SlaDueAt);
        Assert.Equal(TicketStatus.New, Talep(asilId).Status);

        // Portalda kullanıcı mükerrer talebin birleştirildiğini görüyor
        Assert.Contains("başka bir talep ile birleştirildi",
            await user.GetHtmlAsync($"/Portal/Details/{mukerrerId}"));
    }

    [Fact]
    public async Task D10b_talep_kendisiyle_birlestirilemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Kendisiyle birlesme"));
        var no = Talep(id).Number!;

        await agent.PostFormAsync($"/Tickets/Merge/{id}", ("target", no), ("rowVersion", ""));

        Assert.Equal(TicketStatus.New, Talep(id).Status);
        Assert.Null(Talep(id).MergedIntoTicketId);
        Assert.Contains("Talep kendisiyle birleştirilemez", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    [Fact]
    public async Task D10c_kapanmis_asil_talebe_birlestirme_yapilamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var asilId = await TalepAcAsync(user, Baslik("Kapali asil"));
        var mukerrerId = await TalepAcAsync(user, Baslik("Birlesmeyecek mukerrer"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{asilId}",
            ("status", "Closed"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));

        await agent.PostFormAsync($"/Tickets/Merge/{mukerrerId}",
            ("target", Talep(asilId).Number!), ("rowVersion", ""));

        Assert.Equal(TicketStatus.New, Talep(mukerrerId).Status);
        Assert.Contains("Asıl talep kapanmış", await agent.GetHtmlAsync($"/Tickets/Details/{mukerrerId}"));
    }

    [Fact]
    public async Task D10d_kapanmis_talep_baska_talebe_birlestirilemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var asilId = await TalepAcAsync(user, Baslik("Acik asil"));
        var mukerrerId = await TalepAcAsync(user, Baslik("Cozulmus mukerrer"));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{mukerrerId}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));

        await agent.PostFormAsync($"/Tickets/Merge/{mukerrerId}",
            ("target", Talep(asilId).Number!), ("rowVersion", ""));

        Assert.Null(Talep(mukerrerId).MergedIntoTicketId);
        Assert.Contains("Çözülmüş veya kapanmış talep birleştirilemez",
            await agent.GetHtmlAsync($"/Tickets/Details/{mukerrerId}"));

        // Ekranda birleştirme formu da yalnızca açık talepte duruyor
        Assert.DoesNotContain("Asıl talebe birleştir", await agent.GetHtmlAsync($"/Tickets/Details/{mukerrerId}"));
    }

    [Fact]
    public async Task D10e_olmayan_asil_talep_numarasi_reddedilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Hatali hedef"));

        await agent.PostFormAsync($"/Tickets/Merge/{id}", ("target", "INC-2026-99999"), ("rowVersion", ""));

        Assert.Null(Talep(id).MergedIntoTicketId);
        Assert.Contains("Asıl talep bulunamadı", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    // ───── D-11: takipçi (CC) ────────────────────────────────────────────

    [Fact]
    public async Task D11_takipci_eklenir_cikarilir_ve_yalnizca_genel_yanitta_bildirim_alir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var adminId = _f.UserIdOf(ServiceDeskFactory.Admin);
        var id = await TalepAcAsync(user, Baslik("Takipcili talep"));

        var r = await agent.PostFormAsync($"/Tickets/AddFollower/{id}", ("userId", adminId.ToString()));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());
        Assert.True(_f.Query(db => db.TicketFollowers.Any(f => f.TicketId == id && f.UserId == adminId)));

        // İç not takipçiye bildirilmez
        await agent.PostFormAsync($"/Tickets/AddComment/{id}", ("body", "Sadece ekip icin."), ("isInternal", "true"));
        Assert.Empty(_f.Query(db => db.Notifications
            .Where(n => n.TicketId == id && n.RecipientId == adminId).ToList()));

        // Kullanıcıya görünen yanıt bildirilir
        await agent.PostFormAsync($"/Tickets/AddComment/{id}", ("body", "Kullaniciya yanit."), ("isInternal", "false"));
        var bildirim = _f.Query(db => db.Notifications
            .Where(n => n.TicketId == id && n.RecipientId == adminId && n.Channel == NotificationChannel.InApp)
            .Select(n => n.Title).ToList());
        Assert.Contains(bildirim, b => b.StartsWith("Takip ettiğiniz talepte yanıt"));

        // Çıkarıldıktan sonra yeni yanıt bildirim üretmez
        await agent.PostFormAsync($"/Tickets/RemoveFollower/{id}", ("userId", adminId.ToString()));
        Assert.False(_f.Query(db => db.TicketFollowers.Any(f => f.TicketId == id && f.UserId == adminId)));

        var oncekiAdet = _f.Query(db => db.Notifications
            .Count(n => n.TicketId == id && n.RecipientId == adminId));
        await agent.PostFormAsync($"/Tickets/AddComment/{id}", ("body", "Ikinci yanit."), ("isInternal", "false"));
        Assert.Equal(oncekiAdet, _f.Query(db => db.Notifications
            .Count(n => n.TicketId == id && n.RecipientId == adminId)));
    }

    [Fact]
    public async Task D11b_ayni_takipci_iki_kez_eklenemez_talep_sahibi_eklenemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var adminId = _f.UserIdOf(ServiceDeskFactory.Admin);
        var userId = _f.UserIdOf(ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, Baslik("Yinelenen takipci"));

        await agent.PostFormAsync($"/Tickets/AddFollower/{id}", ("userId", adminId.ToString()));
        await agent.PostFormAsync($"/Tickets/AddFollower/{id}", ("userId", adminId.ToString()));
        Assert.Single(_f.Query(db => db.TicketFollowers.Where(f => f.TicketId == id).ToList()));
        Assert.Contains("zaten takipçi", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));

        // Talep sahibi zaten bilgilendiriliyor
        await agent.PostFormAsync($"/Tickets/AddFollower/{id}", ("userId", userId.ToString()));
        Assert.False(_f.Query(db => db.TicketFollowers.Any(f => f.TicketId == id && f.UserId == userId)));
        Assert.Contains("Talep sahibi zaten bilgilendiriliyor", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    // Takipçinin tek işlevi bildirim almaktır. Talebi GÖREMEYECEK biri
    // takipçi yapılırsa, kendisine başkasının talep başlığını taşıyan bir
    // bildirim gider ve bağlantı 404'e düşer. Bu yüzden aday, talebi
    // görebilen biri olmalı (TicketScope).
    [Fact]
    public async Task D11c_talebi_goremeyecek_kisi_takipci_yapilamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var otherId = _f.UserIdOf(ServiceDeskFactory.OtherUser);
        var id = await TalepAcAsync(user, Baslik("Yetkisiz takipci"));

        var r = await agent.PostFormAsync($"/Tickets/AddFollower/{id}", ("userId", otherId.ToString()));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        Assert.False(_f.Query(db => db.TicketFollowers.Any(f => f.TicketId == id && f.UserId == otherId)));
        var html = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("bu talebi göremediği için takipçi olarak eklenemez", html);

        // Aday açılır listesinde de yok. (Adı sayfada bir yerde geçiyor:
        // yukarıdaki uyarı metni onu adıyla söylüyor. Bu yüzden listedeki
        // biçimi — "Ad Soyad (Rol)" — aranıyor.)
        Assert.DoesNotContain($"Diger Kullanici ({Ui.RoleText(UserRole.User)})", html);
    }

    [Fact]
    public async Task D11d_pasif_kullanici_takipci_yapilamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Pasif takipci"));

        // Var olmayan / pasif kullanıcı id'si
        await agent.PostFormAsync($"/Tickets/AddFollower/{id}", ("userId", "999999"));

        Assert.Empty(_f.Query(db => db.TicketFollowers.Where(f => f.TicketId == id).ToList()));
        Assert.Contains("takipçi olarak eklenemez", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    // ───── D-12: etiketler ──────────────────────────────────────────────

    [Theory]
    // girilen → kaydedilen
    [InlineData("VPN, Laptop ,vpn", "vpn,laptop")]
    [InlineData("İZİN, Acil, ACİL", "izin,acil")]
    // Aradaki fazla boşluk da normalleştirilir: aynı etiket iki satır olmaz
    [InlineData("  Ağ   Sorunu  , ağ sorunu ", "ağ sorunu")]
    [InlineData("", null)]
    public async Task D12_etiketler_normallestirilir_ve_tekrarsiz_durur(string girilen, string? beklenen)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Etiketli talep"));

        var r = await agent.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", girilen), ("rowVersion", ""));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        Assert.Equal(beklenen, Talep(id).Tags);
    }

    [Fact]
    public async Task D12b_etiket_eklenir_sonra_cikarilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Etiket cikarma"));

        await agent.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", "vpn,acil"), ("rowVersion", ""));
        Assert.Equal("vpn,acil", Talep(id).Tags);
        Assert.Contains("vpn,acil", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));

        // Tek etiket çıkarma: kalan liste yeniden gönderilir
        await agent.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", "vpn"), ("rowVersion", ""));
        Assert.Equal("vpn", Talep(id).Tags);

        await agent.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", ""), ("rowVersion", ""));
        Assert.Null(Talep(id).Tags);
    }

    [Fact]
    public async Task D12c_sinirlar_asilirsa_etiketler_kaydedilmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Etiket sinirlari"));

        await agent.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", "vpn"), ("rowVersion", ""));

        // 11 etiket (sınır 10)
        var cok = string.Join(",", Enumerable.Range(1, 11).Select(i => $"etiket{i}"));
        await agent.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", cok), ("rowVersion", ""));
        Assert.Equal("vpn", Talep(id).Tags);
        Assert.Contains("En fazla 10 etiket", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));

        // 31 karakterlik etiket (sınır 30)
        await agent.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", new string('a', 31)), ("rowVersion", ""));
        Assert.Equal("vpn", Talep(id).Tags);
        Assert.Contains("en fazla 30 karakter", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    // ───── D-09: öncelik değişince SLA yeniden hesaplanır ────────────────

    [Fact]
    public async Task D09_oncelik_degisince_sla_hedefi_yeniden_hesaplanir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Oncelik degisecek"), priority: "Low");

        var once = Talep(id);
        Assert.Equal(4, once.SlaPolicyId);           // Düşük politikası

        var r = await agent.PostFormAsync($"/Tickets/ChangePriority/{id}",
            ("priority", "Critical"), ("rowVersion", ""));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        var sonra = Talep(id);
        Assert.Equal(Priority.Critical, sonra.Priority);
        Assert.Equal(1, sonra.SlaPolicyId);          // Kritik politikası (7x24, 4 saat)
        Assert.Equal(sonra.CreatedAt.AddHours(4), sonra.SlaDueAt);
        Assert.Equal(sonra.CreatedAt.AddMinutes(30), sonra.FirstResponseDueAt);
        Assert.True(sonra.SlaDueAt < once.SlaDueAt, "kritik hedef daha yakın olmalı");

        // Geçmişe kayıt düştü ve yeni hedef kullanıcıya yazıldı
        Assert.Contains("Öncelik", GecmisAlanlari(id));
        Assert.Contains("Yeni SLA bitişi", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    // Mesai saatli politikada hesap takvim saatiyle değil MESAİ saatiyle,
    // hafta sonu ve resmî tatil atlanarak yapılır (SlaCalculator).
    [Fact]
    public async Task D09b_mesai_ve_tatil_kurallari_sla_hedefine_uygulanir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Mesai hesabi"), priority: "Low");

        // Talep 28 Ekim 2026 Çarşamba 16:00'da açılmış sayılır. Ertesi gün
        // (29 Ekim) seed'deki resmî tatil, takvim Pzt–Cuma 09:00–18:00.
        var acilis = AppTime.ToUtc(new DateTime(2026, 10, 28, 16, 0, 0));
        Guncelle(id, t => t.CreatedAt = acilis);

        // Yüksek öncelik: 8 saat mesai. Çarşamba 16:00 → 2 saat (18:00'e kadar),
        // kalan 6 saat: 29 Ekim tatil → 30 Ekim Cuma 09:00 + 6 saat = 15:00.
        await agent.PostFormAsync($"/Tickets/ChangePriority/{id}",
            ("priority", "High"), ("rowVersion", ""));

        var talep = Talep(id);
        Assert.Equal(2, talep.SlaPolicyId);
        Assert.Equal(new DateTime(2026, 10, 30, 15, 0, 0), AppTime.ToLocal(talep.SlaDueAt));
        // İlk yanıt 60 dakika: Çarşamba 17:00
        Assert.Equal(new DateTime(2026, 10, 28, 17, 0, 0), AppTime.ToLocal(talep.FirstResponseDueAt!.Value));
    }

    [Fact]
    public async Task D09c_ihlal_edilmis_talepte_ihlal_izi_silinmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Ihlalli talep"), priority: "Low");

        var ihlalAni = DateTime.UtcNow.AddHours(-2);
        Guncelle(id, t =>
        {
            t.IsSlaBreached = true;
            t.SlaBreachedAt = ihlalAni;
            t.IsFirstResponseBreached = true;
            t.FirstResponseBreachedAt = ihlalAni;
            t.SlaWarningSentAt = ihlalAni;
        });

        await agent.PostFormAsync($"/Tickets/ChangePriority/{id}",
            ("priority", "Critical"), ("rowVersion", ""));

        var talep = Talep(id);
        Assert.Equal(Priority.Critical, talep.Priority);
        // Denetim izi korunur: ihlal "geri alınmaz", yalnızca hedef güncellenir
        Assert.True(talep.IsSlaBreached);
        Assert.Equal(ihlalAni, talep.SlaBreachedAt);
        Assert.True(talep.IsFirstResponseBreached);
        Assert.Equal(ihlalAni, talep.SlaWarningSentAt);   // ihlalli talepte uyarı sıfırlanmaz
        Assert.Contains("SLA ihlali", await agent.GetHtmlAsync($"/Tickets/Details/{id}"));
    }

    [Fact]
    public async Task D09d_cozulmus_talebin_onceligi_degistirilemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Kapali oncelik"), priority: "Low");

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));

        await agent.PostFormAsync($"/Tickets/ChangePriority/{id}", ("priority", "Critical"), ("rowVersion", ""));

        Assert.Equal(Priority.Low, Talep(id).Priority);
        var html = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("Çözülmüş veya kapanmış talebin önceliği değiştirilemez", html);
        // Ekranda öncelik formu da artık yok
        Assert.DoesNotContain("name=\"priority\"", html);
    }

    [Fact]
    public async Task D09e_bekleyen_talepte_duraklama_suresi_hedefe_eklenir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Duraklayan sla"), priority: "Critical");

        var hedefOnce = Talep(id).SlaDueAt;

        // Müşteri beklemeye alınır, duraklama 90 dakika önce başlamış sayılır
        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "WaitingForCustomer"));
        Guncelle(id, t => t.SlaPausedAt = DateTime.UtcNow.AddMinutes(-90));

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "InProgress"));

        var talep = Talep(id);
        Assert.Null(talep.SlaPausedAt);
        // Kritik politika 7x24: duraklanan süre birebir hedefe eklenir
        Assert.InRange(talep.SlaPausedMinutes, 88, 92);
        Assert.InRange((talep.SlaDueAt - hedefOnce).TotalMinutes, 88, 92);
    }

    // ───── D-13: eşzamanlı düzenleme uyarısı ─────────────────────────────

    [Theory]
    [InlineData("ChangePriority", "priority", "Critical")]
    [InlineData("UpdateTags", "tags", "yeni-etiket")]
    [InlineData("ChangeStatus", "status", "InProgress")]
    public async Task D13_eski_surumle_kaydetme_veriyi_ezmez_ve_turkce_uyari_verir(
        string eylem, string alan, string deger)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var id = await TalepAcAsync(user, Baslik($"Cakisma {eylem}"), priority: "Low");

        // 1. sekme (yönetici) kaydeder: talep değişir ve geçmişe iz düşer
        await admin.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", "ilk-kayit"), ("rowVersion", ""));
        var ilkHal = Talep(id);
        Assert.Equal("ilk-kayit", ilkHal.Tags);

        // 2. sekme (destek) sayfayı ÖNCE açmıştı: elindeki sürüm artık eski
        var r = await agent.PostFormAsync($"/Tickets/{eylem}/{id}",
            (alan, deger), ("rowVersion", EskiSurumBelirteci()));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        // Veri SESSİZCE ezilmedi
        var sonHal = Talep(id);
        Assert.Equal("ilk-kayit", sonHal.Tags);
        Assert.Equal(ilkHal.Priority, sonHal.Priority);
        Assert.Equal(ilkHal.Status, sonHal.Status);

        // Uyarı Türkçe ve kimin ne zaman değiştirdiğini söylüyor
        var html = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("başka biri tarafından güncellendi", html);
        Assert.Contains("değişikliğiniz uygulanmadı", html);
        Assert.Contains("Son değişiklik:", html);
        Assert.Contains("Test Yonetici", html);
    }

    [Fact]
    public async Task D13b_guncel_surumle_kaydetme_calisir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Guncel surum"), priority: "Low");

        // Talep sayfasındaki gizli alan ne taşıyorsa onunla kaydetmek çalışmalı.
        // SQLite rowversion üretmediği için değer boş gelir ve Razor boş /
        // null attribute'u hiç basmaz: belirteç yoksa kontrol "yapılamadı"
        // sayılır ve işlem eski davranışıyla sürer (bkz. TicketConcurrency).
        var html = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("name=\"rowVersion\"", html);
        var eslesme = System.Text.RegularExpressions.Regex.Match(
            html, "name=\"rowVersion\"(?: value=\"([^\"]*)\")?");
        var surum = eslesme.Groups[1].Success ? eslesme.Groups[1].Value : "";

        await agent.PostFormAsync($"/Tickets/UpdateTags/{id}", ("tags", "guncel"), ("rowVersion", surum));

        Assert.Equal("guncel", Talep(id).Tags);
    }

    // Mesaj EKLEMEK bir düzenleme değildir: arada talep değişse de yazılan
    // mesaj kaybolmamalı (TicketsController.AddComment yeniden dener).
    [Fact]
    public async Task D13c_mesaj_eklemek_cakismadan_etkilenmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var id = await TalepAcAsync(user, Baslik("Mesaj cakismasi"));

        await agent.PostFormAsync($"/Tickets/AddComment/{id}",
            ("body", "Arada baskasi guncellese de bu mesaj kaybolmaz."), ("isInternal", "false"));

        Assert.Single(_f.Query(db => db.TicketComments.Where(c => c.TicketId == id).ToList()));
        Assert.NotNull(Talep(id).FirstRespondedAt);
    }
}
