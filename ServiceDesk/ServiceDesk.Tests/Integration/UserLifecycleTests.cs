using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// ───── ARŞİV GEÇMİŞİ, KVKK ANONİMLEŞTİRME VE TRANSFER (SDS-272 / 273 / 274) ──
//
// Üçü de kullanıcı ya da talebin sahipliğini değiştiren, çoğu GERİ ALINAMAZ
// yönetici işlemleri. Testler bellek içi SQLite veritabanında koşar: geliştirme
// veritabanına (ServiceDeskDb) dokunulmaz, her test sınıfı kendi temiz
// veritabanını alır.
public class UserLifecycleTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;

    public UserLifecycleTests(ServiceDeskFactory factory) => _factory = factory;

    private const string TokenSayfasi = "/Users";
    private const string GecerliSifre = "Yasam.Dongusu.2026!x";
    private static int _sayac;

    private static string TekilTelefon() =>
        $"0533{Interlocked.Increment(ref _sayac) + 1000000:D7}";

    // ───── yardımcılar ──────────────────────────────────────────────────

    private async Task<(int Id, string Email, string Ad)> PersonelOlusturAsync(
        TestBrowser admin, string etiket, UserRole rol = UserRole.Agent, int? ekipId = 1)
    {
        var eposta = $"yasam-{etiket}-{Guid.NewGuid():N}@test.local".ToLowerInvariant();

        var alanlar = new List<(string, string)>
        {
            ("Id", "0"),
            ("FirstName", "Yasam"),
            ("LastName", etiket),
            ("Email", eposta),
            ("PhoneNumber", TekilTelefon()),
            ("Password", GecerliSifre),
            ("ConfirmPassword", GecerliSifre),
            ("Role", rol.ToString()),
            ("IsActive", "true")
        };
        if (ekipId != null) alanlar.Add(("TeamId", ekipId.Value.ToString()));

        var r = await admin.PostFormAsync("/Users/Edit", TokenSayfasi, alanlar.ToArray());
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        return _factory.Query(db => db.Users
            .Where(u => u.Email == eposta)
            .Select(u => new ValueTuple<int, string, string>(u.Id, u.Email, u.FirstName + " " + u.LastName))
            .Single());
    }

    private async Task<HttpResponseMessage> KullaniciKaydetAsync(
        TestBrowser admin, int id, string etiket, UserRole rol, int? ekipId, bool aktif)
    {
        var mevcut = _factory.Query(db => db.Users
            .Where(u => u.Id == id)
            .Select(u => new { u.Email, u.PhoneNumber })
            .Single());

        var alanlar = new List<(string, string)>
        {
            ("Id", id.ToString()),
            ("FirstName", "Yasam"),
            ("LastName", etiket),
            ("Email", mevcut.Email),
            ("PhoneNumber", mevcut.PhoneNumber ?? TekilTelefon()),
            ("Role", rol.ToString())
        };
        if (ekipId != null) alanlar.Add(("TeamId", ekipId.Value.ToString()));

        // IsActive AÇIKÇA gönderilir. UserFormVm.IsActive varsayılanı true
        // olduğu için alan formdan çıkarılırsa model bağlama onu true bırakır
        // ve "pasifleştirme" hiç gerçekleşmez. Razor'daki asp-for checkbox'ı
        // da işaretsizken yanındaki gizli alanla "false" gönderir; test
        // tarayıcının yaptığını birebir taklit ediyor.
        alanlar.Add(("IsActive", aktif ? "true" : "false"));

        return await admin.PostFormAsync("/Users/Edit", TokenSayfasi, alanlar.ToArray());
    }

    // Belirli kişiye atanmış açık talep üretir
    private int AcikTalepAc(string baslik, int? assigneeId, int? teamId = 1)
    {
        return _factory.Query(db =>
        {
            var requester = db.Users.First(u => u.Email == ServiceDeskFactory.User.Email);
            var t = new Ticket
            {
                Title = baslik,
                Description = "Yaşam döngüsü testi",
                Type = TicketType.Incident,
                Priority = Priority.Medium,
                CategoryId = 2,
                RequesterId = requester.Id,
                RequesterName = requester.FullName,
                AssigneeId = assigneeId,
                AssignedTeamId = teamId,
                Status = TicketStatus.InProgress,
                ApprovalStatus = ApprovalStatus.NotRequired,
                CreatedAt = DateTime.UtcNow.AddHours(-2),
                SlaDueAt = DateTime.UtcNow.AddHours(10)
            };
            db.Tickets.Add(t);
            db.SaveChanges();
            t.Number = Ui.BuildTicketNumber(t);
            db.SaveChanges();
            return t.Id;
        });
    }

    private Ticket Talep(int id) =>
        _factory.Query(db => db.Tickets.IgnoreQueryFilters().AsNoTracking().First(t => t.Id == id));

    private List<TicketHistory> Gecmis(int ticketId) =>
        _factory.Query(db => db.TicketHistories
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(h => h.TicketId == ticketId)
            .OrderBy(h => h.Id)
            .ToList());

    private static string RowVersion(Ticket t) =>
        t.RowVersion == null ? "" : Convert.ToBase64String(t.RowVersion);

    // ═════════════════ SDS-272: arşiv / geri yükleme geçmişi ═════════════

    [Fact]
    public async Task Arsivleme_ve_geri_yukleme_zaman_cizelgesinde_gorunur()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var adminAd = _factory.Query(db => db.Users
            .Where(u => u.Email == ServiceDeskFactory.Admin.Email)
            .Select(u => u.FirstName + " " + u.LastName).Single());

        var ticketId = AcikTalepAc("Arşiv geçmişi testi", assigneeId: null);
        var gerekce = "Yinelenen kayıt — demo";

        // ── Arşivle ──
        var r = await admin.PostFormAsync("/Tickets/SoftDelete", "/Tickets",
            ("id", ticketId.ToString()),
            ("reason", gerekce),
            ("rowVersion", RowVersion(Talep(ticketId))));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);
        Assert.True(Talep(ticketId).IsDeleted);

        var arsivKayitlari = Gecmis(ticketId).Where(TicketArchiveHistory.IsArchiveEvent).ToList();
        Assert.Single(arsivKayitlari);
        Assert.Equal(TicketArchiveHistory.ActiveLabel, arsivKayitlari[0].OldValue);
        Assert.Contains(TicketArchiveHistory.ArchivedLabel, arsivKayitlari[0].NewValue!);
        Assert.Contains(gerekce, arsivKayitlari[0].NewValue!);     // neden kayda geçti

        // ── ARŞİVLENMİŞ talebin detayı: geçmiş soft-delete filtresine takılmıyor ──
        var arsivliHtml = await admin.GetHtmlAsync($"/Tickets/Details/{ticketId}");
        Assert.Contains(TicketArchiveHistory.FieldName, arsivliHtml);       // "Arşiv durumu"
        Assert.Contains(TicketArchiveHistory.ArchivedLabel, arsivliHtml);
        Assert.Contains(gerekce, arsivliHtml);
        Assert.Contains(adminAd, arsivliHtml);                              // kaydı kim yaptı

        // Zaman Türkiye saatiyle
        var beklenenSaat = AppTime.ToLocal(arsivKayitlari[0].ChangedAt).ToString("dd.MM.yyyy HH:mm");
        Assert.Contains(beklenenSaat, arsivliHtml);

        // ── Geri yükle ──
        r = await admin.PostFormAsync("/Tickets/Restore", "/Tickets", ("id", ticketId.ToString()));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);
        Assert.False(Talep(ticketId).IsDeleted);

        var hepsi = Gecmis(ticketId).Where(TicketArchiveHistory.IsArchiveEvent).ToList();
        Assert.Equal(2, hepsi.Count);

        // Sıra doğru: önce arşiv, sonra geri yükleme
        Assert.Contains(TicketArchiveHistory.ArchivedLabel, hepsi[0].NewValue!);
        Assert.Equal(TicketArchiveHistory.RestoredLabel, hepsi[1].NewValue);
        Assert.Contains(gerekce, hepsi[1].OldValue!);               // eski neden korundu
        Assert.True(hepsi[1].ChangedAt >= hepsi[0].ChangedAt);

        // Geri yüklenmiş talepte iki kayıt da görünüyor
        var geriHtml = await admin.GetHtmlAsync($"/Tickets/Details/{ticketId}");
        Assert.Contains(TicketArchiveHistory.RestoredLabel, geriHtml);
        Assert.Contains(TicketArchiveHistory.ArchivedLabel, geriHtml);

        // Eylem adı Türkçe ve zaman çizelgesinde "Arşiv" etiketiyle vurgulanmış
        Assert.Matches("tag-amber[^>]*>\\s*Arşiv", geriHtml);
    }

    [Fact]
    public async Task Arsivlenmis_talebin_tum_gecmisi_gizlenmez()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var ticketId = AcikTalepAc("Arşiv geçmiş gizleme testi", assigneeId: null);

        // Arşivden ÖNCE başka bir geçmiş kaydı oluştur (öncelik değişikliği)
        _factory.Query(db =>
        {
            db.TicketHistories.Add(new TicketHistory
            {
                TicketId = ticketId, Field = "Öncelik", OldValue = "Orta", NewValue = "Yüksek",
                ChangedById = db.Users.First(u => u.Role == UserRole.Admin).Id,
                ChangedAt = DateTime.UtcNow.AddMinutes(-30)
            });
            return db.SaveChanges();
        });

        await admin.PostFormAsync("/Tickets/SoftDelete", "/Tickets",
            ("id", ticketId.ToString()),
            ("reason", "Gizleme testi"),
            ("rowVersion", RowVersion(Talep(ticketId))));

        // Arşivlenmiş talebin detayında arşiv ÖNCESİ kayıt da görünüyor:
        // TicketHistory'nin global soft-delete süzgeci (h => !h.Ticket.IsDeleted)
        // Details sorgusundaki IgnoreQueryFilters ile aşılıyor
        var html = await admin.GetHtmlAsync($"/Tickets/Details/{ticketId}");
        Assert.Contains("Öncelik", html);
        Assert.Contains("Yüksek", html);
        Assert.Contains("Arşiv durumu", html);

        // Ve "değişiklik yapılmadı" boş durumu GÖRÜNMÜYOR
        Assert.DoesNotContain("Talep açıldığından beri değişiklik yapılmadı", html);
    }

    // ═════════════════ SDS-273: KVKK anonimleştirme ══════════════════════

    [Fact]
    public async Task Anonimlestirme_kisisel_verileri_maskeler()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (id, eposta, ad) = await PersonelOlusturAsync(admin, "kvkk", UserRole.User, ekipId: null);

        // Kişiye ait izler: kendi açtığı talep, giriş denemesi, oturum kaydı
        var ticketId = _factory.Query(db =>
        {
            var t = new Ticket
            {
                Title = "KVKK talep testi",
                Description = "Anonimleştirme testi",
                Type = TicketType.Incident,
                Priority = Priority.Low,
                CategoryId = 2,
                RequesterId = id,
                RequesterName = ad,
                Status = TicketStatus.New,
                ApprovalStatus = ApprovalStatus.NotRequired,
                CreatedAt = DateTime.UtcNow,
                SlaDueAt = DateTime.UtcNow.AddDays(1)
            };
            db.Tickets.Add(t);
            db.LoginAttempts.Add(new LoginAttempt
            {
                Email = eposta, Result = LoginResult.WrongPassword,
                IpAddress = "10.9.0.1", UserId = id, AttemptedAt = DateTime.UtcNow
            });
            db.SaveChanges();
            t.Number = Ui.BuildTicketNumber(t);
            db.SaveChanges();
            return t.Id;
        });

        // Pasifleştirme denetim kaydı: ayrıntısında ad VE e-posta geçiyor
        await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", id.ToString()), ("isActive", "false"));
        await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", id.ToString()), ("isActive", "true"));

        Assert.Contains(eposta, _factory.Query(db => db.AuditLogs
            .Where(a => a.Detail != null && a.Detail.Contains(eposta))
            .Select(a => a.Detail!).ToList()).DefaultIfEmpty("").First());

        // ── Anonimleştir ──
        var r = await admin.PostFormAsync("/Users/Anonymize", TokenSayfasi, ("id", id.ToString()));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var user = _factory.Query(db => db.Users.AsNoTracking().First(u => u.Id == id));

        // Kimlik alanları maskelendi
        Assert.Equal(UserAnonymizationPolicy.FirstNamePlaceholder, user.FirstName);
        Assert.Equal(UserAnonymizationPolicy.LastNamePlaceholder(id), user.LastName);
        Assert.Equal(UserAnonymizationPolicy.EmailPlaceholder(id), user.Email);
        Assert.Null(user.PhoneNumber);
        Assert.False(user.IsActive);
        Assert.Null(user.DepartmentId);
        Assert.Null(user.TeamId);
        Assert.Null(user.LastLoginAt);
        Assert.True(UserAnonymizationPolicy.IsAnonymized(user));

        // Kimlik doğrulama izleri silindi
        Assert.Empty(_factory.Query(db => db.PasswordHistories.Where(h => h.UserId == id).ToList()));
        Assert.Empty(_factory.Query(db => db.PasswordResetTokens.Where(t => t.UserId == id).ToList()));
        Assert.Empty(_factory.Query(db => db.UserActiveSessions.Where(s => s.UserId == id).ToList()));

        // Giriş denemelerindeki e-posta scrub edildi
        Assert.Empty(_factory.Query(db => db.LoginAttempts.Where(a => a.Email == eposta).ToList()));

        // TALEPTEKİ görünen ad scrub edildi (SDS-273 düzeltmesi)
        Assert.Equal(UserAnonymizationPolicy.FullNamePlaceholder(id), Talep(ticketId).RequesterName);
        Assert.DoesNotContain(ad, Talep(ticketId).RequesterName);

        // DENETİM AYRINTISINDA eski e-posta ve ad kalmadı (SDS-273 düzeltmesi)
        var sizdiranlar = _factory.Query(db => db.AuditLogs
            .Where(a => a.Detail != null && (a.Detail.Contains(eposta) || a.Detail.Contains(ad)))
            .Select(a => a.Detail!)
            .ToList());
        Assert.Empty(sizdiranlar);

        Assert.Empty(_factory.Query(db => db.AuditLogs.Where(a => a.Email == eposta).ToList()));

        // UserAnonymized kaydı var, kritik ve kişisel veri taşımıyor
        var kayit = _factory.Query(db => db.AuditLogs
            .Where(a => a.Action == AuditAction.UserAnonymized)
            .OrderByDescending(a => a.Id).First());
        Assert.True(AdminCriticalAudit.IsCritical(kayit.Action));
        Assert.Contains($"#{id}", kayit.Detail!);
        Assert.DoesNotContain(eposta, kayit.Detail!);
        Assert.DoesNotContain(ad, kayit.Detail!);
    }

    [Fact]
    public async Task Anonimlestirilen_kullanici_giris_yapamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (id, eposta, _) = await PersonelOlusturAsync(admin, "giris", UserRole.User, ekipId: null);

        await admin.PostFormAsync("/Users/Anonymize", TokenSayfasi, ("id", id.ToString()));

        // Eski e-posta + eski şifre ile giriş: OTP adımına bile geçilmemeli
        using var anon = TestBrowser.Anonymous(_factory);
        var r = await anon.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", eposta), ("Password", GecerliSifre));

        Assert.NotEqual("/Account/OtpChannel", r.Location());

        // Yer tutucu e-posta ile de girilemez (şifre kullanılamaz hale geldi)
        var r2 = await anon.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", UserAnonymizationPolicy.EmailPlaceholder(id)), ("Password", GecerliSifre));
        Assert.NotEqual("/Account/OtpChannel", r2.Location());
    }

    [Fact]
    public async Task Anonimlestirme_geri_alinamaz_ve_tekrarlanamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (id, _, _) = await PersonelOlusturAsync(admin, "tekrar", UserRole.User, ekipId: null);

        await admin.PostFormAsync("/Users/Anonymize", TokenSayfasi, ("id", id.ToString()));
        var ilkHal = _factory.Query(db => db.Users.AsNoTracking().First(u => u.Id == id));

        // İkinci deneme kaydı DEĞİŞTİRMEZ
        var r = await admin.PostFormAsync("/Users/Anonymize", TokenSayfasi, ("id", id.ToString()));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var ikinciHal = _factory.Query(db => db.Users.AsNoTracking().First(u => u.Id == id));
        Assert.Equal(ilkHal.Email, ikinciHal.Email);
        Assert.Equal(ilkHal.FirstName, ikinciHal.FirstName);

        // Düzenleme ekranı kilitli ve geri alınamazlık yazılı
        var html = await admin.GetHtmlAsync($"/Users/Edit/{id}");
        Assert.Contains("Anonimleştirilmiş (KVKK)", html);
        Assert.Contains("yeniden aktifleştirilemez", html);

        // Onay adımı geri alınamazlığı açıkça söylüyor (başka bir hesapta)
        var (digerId, _, _) = await PersonelOlusturAsync(admin, "onay", UserRole.User, ekipId: null);
        var liste = await admin.GetHtmlAsync($"/Users/Edit/{digerId}");
        Assert.Contains("geri alınamaz", liste);
    }

    [Fact]
    public async Task Anonimlestirme_acik_talepleri_birakir_ve_sayisini_bildirir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (id, _, _) = await PersonelOlusturAsync(admin, "acik-talep");

        var t1 = AcikTalepAc("KVKK açık talep 1", id);
        var t2 = AcikTalepAc("KVKK açık talep 2", id);

        var slaOnce = Talep(t1).SlaDueAt;

        await admin.PostFormAsync("/Users/Anonymize", TokenSayfasi, ("id", id.ToString()));

        // Atama kalktı, ekip kuyruğu korundu, SLA bozulmadı
        foreach (var tid in new[] { t1, t2 })
        {
            var t = Talep(tid);
            Assert.Null(t.AssigneeId);
            Assert.NotNull(t.AssignedTeamId);
            Assert.Equal(TicketStatus.InProgress, t.Status);
        }
        Assert.Equal(slaOnce, Talep(t1).SlaDueAt);

        // Talep geçmişine kayıt düştü ve YER TUTUCU ad yazıldı (gerçek ad değil)
        // Geçmiş AppDbContext.SaveChanges tarafından OTOMATİK yazılır
        // (BuildHistory → "Atanan"). Eski değer kaydedilirken kullanıcı adı
        // veritabanından okunur; anonimleştirme sırasında bu ad artık yer
        // tutucudur, yani geçmişe gerçek ad yazılmaz.
        var gecmis = Gecmis(t1).Where(h => h.Field == "Atanan").ToList();
        Assert.NotEmpty(gecmis);
        Assert.Equal("Atanmadı", gecmis[^1].NewValue);
        Assert.DoesNotContain("Yasam", gecmis[^1].OldValue ?? "");

        // Yöneticiye kaç talebin bırakıldığı bildirildi
        var html = await admin.GetHtmlAsync("/Users");
        Assert.Contains("2 açık talep atamasız bırakıldı", html);
    }

    [Theory]
    [InlineData(false)]   // Agent
    [InlineData(true)]    // User
    public async Task Anonimlestirme_yalnizca_yonetici_tarafindan_yapilabilir(bool sonKullanici)
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (id, eposta, _) = await PersonelOlusturAsync(admin, sonKullanici ? "yetki-u" : "yetki-a",
            UserRole.User, ekipId: null);

        var hesap = sonKullanici ? ServiceDeskFactory.User : ServiceDeskFactory.Agent;
        using var baskasi = await TestBrowser.LoginAsync(_factory, hesap);

        var r = await baskasi.PostFormAsync("/Users/Anonymize", "/Profile", ("id", id.ToString()));

        // Yetkisiz rol kendi alanına yönlendirilir, kayıt DEĞİŞMEZ
        Assert.NotEqual("/Users", r.Location());
        Assert.Equal(eposta, _factory.Query(db => db.Users.AsNoTracking().First(u => u.Id == id).Email));
        Assert.False(UserAnonymizationPolicy.IsAnonymized(
            _factory.Query(db => db.Users.AsNoTracking().First(u => u.Id == id))));
    }

    // KVKK KISITI: içerik alanları anonimleştirilmez. Bu bilinçli bir
    // karardır (talep geçmişi ISO 9001 md. 7.5 kapsamında korunur) ama
    // bilinmesi gerekir: kullanıcı yorumuna kendi adını / telefonunu
    // yazdıysa o metin kalır.
    [Fact]
    public async Task Anonimlestirme_icerik_alanlarina_dokunmaz_bilinen_kisit()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (id, _, _) = await PersonelOlusturAsync(admin, "icerik", UserRole.User, ekipId: null);

        const string yorumMetni = "Bana 0532 111 22 33 numarasından ulaşabilirsiniz";
        var ticketId = _factory.Query(db =>
        {
            var t = new Ticket
            {
                Title = "İçerik kısıtı testi",
                Description = "Adım Yasam icerik, telefonum 0532 111 22 33",
                Type = TicketType.Incident,
                Priority = Priority.Low,
                CategoryId = 2,
                RequesterId = id,
                RequesterName = "Yasam icerik",
                Status = TicketStatus.New,
                ApprovalStatus = ApprovalStatus.NotRequired,
                CreatedAt = DateTime.UtcNow,
                SlaDueAt = DateTime.UtcNow.AddDays(1)
            };
            db.Tickets.Add(t);
            db.SaveChanges();
            db.TicketComments.Add(new TicketComment
            {
                TicketId = t.Id, AuthorId = id, Body = yorumMetni, CreatedAt = DateTime.UtcNow
            });
            t.Number = Ui.BuildTicketNumber(t);
            db.SaveChanges();
            return t.Id;
        });

        await admin.PostFormAsync("/Users/Anonymize", TokenSayfasi, ("id", id.ToString()));

        var talep = Talep(ticketId);

        // Görünen ad scrub edildi...
        Assert.Equal(UserAnonymizationPolicy.FullNamePlaceholder(id), talep.RequesterName);

        // ...ama başlık, açıklama ve yorum metni KORUNUR (bilinen kısıt)
        Assert.Equal("İçerik kısıtı testi", talep.Title);
        Assert.Contains("0532 111 22 33", talep.Description);
        Assert.Equal(yorumMetni, _factory.Query(db => db.TicketComments
            .IgnoreQueryFilters().AsNoTracking()
            .First(c => c.TicketId == ticketId).Body));
    }

    // ═════════════════ SDS-274: transfer ve pasifleştirme ════════════════

    [Fact]
    public async Task Ekip_degisiminde_acik_talepler_yeniden_atanir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Aynı ekipte devralacak biri olsun (fabrikanın seed agent'ı ekip 1'de)
        var (id, _, ad) = await PersonelOlusturAsync(admin, "transfer", UserRole.Agent, ekipId: 1);
        var devralanId = _factory.UserIdOf(ServiceDeskFactory.Agent);

        var ticketId = AcikTalepAc("Transfer testi", id, teamId: 1);
        var kapaliId = _factory.Query(db =>
        {
            var t = db.Tickets.IgnoreQueryFilters().First(x => x.Id == ticketId);
            var kapali = new Ticket
            {
                Title = "Transfer kapalı talep", Description = "x",
                Type = TicketType.Incident, Priority = Priority.Low, CategoryId = 2,
                RequesterId = t.RequesterId, RequesterName = t.RequesterName,
                AssigneeId = id, AssignedTeamId = 1,
                Status = TicketStatus.Closed, ApprovalStatus = ApprovalStatus.NotRequired,
                CreatedAt = DateTime.UtcNow.AddDays(-1), SlaDueAt = DateTime.UtcNow,
                ResolvedAt = DateTime.UtcNow.AddHours(-1), ClosedAt = DateTime.UtcNow.AddHours(-1)
            };
            db.Tickets.Add(kapali);
            db.SaveChanges();
            return kapali.Id;
        });

        // Ekibi kaldır (1 → yok): DepartmentTransferRules.RequiresReassignment true
        var r = await KullaniciKaydetAsync(admin, id, "transfer", UserRole.Agent, ekipId: null, aktif: true);
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        // AÇIK talep devredildi
        var talep = Talep(ticketId);
        Assert.NotEqual(id, talep.AssigneeId);
        Assert.Equal(devralanId, talep.AssigneeId);
        Assert.Equal(1, talep.AssignedTeamId);                 // ekip kuyruğu korundu

        // KAPALI talep dokunulmadı
        Assert.Equal(id, Talep(kapaliId).AssigneeId);

        // Talep geçmişine kayıt düştü: kimden kime (SDS-274 düzeltmesi)
        var gecmis = Gecmis(ticketId).Where(h => h.Field == "Atanan").ToList();
        Assert.NotEmpty(gecmis);
        Assert.Equal(ad, gecmis[^1].OldValue);
        Assert.False(string.IsNullOrWhiteSpace(gecmis[^1].NewValue));
        Assert.NotEqual("Atanmadı", gecmis[^1].NewValue);

        // Yeni atanana bildirim gitti
        var bildirim = _factory.Query(db => db.Notifications
            .Where(n => n.RecipientId == devralanId
                        && n.TicketId == ticketId
                        && n.Channel == NotificationChannel.InApp)
            .ToList());
        Assert.NotEmpty(bildirim);
        Assert.Contains("Transfer nedeniyle", bildirim[0].Title);

        // Yöneticiye kaç talebin taşındığı bildirildi
        var html = await admin.GetHtmlAsync("/Users");
        Assert.Contains("1 yeniden atandı", html);

        // Denetim kaydı
        Assert.NotEmpty(_factory.Query(db => db.AuditLogs
            .Where(a => a.Action == AuditAction.DepartmentTransferReassigned).ToList()));
    }

    [Fact]
    public async Task Devralacak_kimse_yoksa_talep_atamasiz_kalir_ve_uyari_verilir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Kimsenin olmadığı yeni bir ekip: tek üye transfer edilecek kişi
        var ekipId = _factory.Query(db =>
        {
            var birim = db.Departments.OrderBy(d => d.Id).First();
            var ekip = new Team { Name = "Yalnız Ekip " + Guid.NewGuid().ToString("N")[..6],
                                  DepartmentId = birim.Id, IsActive = true };
            db.Teams.Add(ekip);
            db.SaveChanges();
            return ekip.Id;
        });

        var (id, _, ad) = await PersonelOlusturAsync(admin, "yalniz", UserRole.Agent, ekipId);
        var ticketId = AcikTalepAc("Devralan yok testi", id, teamId: ekipId);

        var r = await KullaniciKaydetAsync(admin, id, "yalniz", UserRole.Agent, ekipId: null, aktif: true);
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        // Talep atamasız kaldı ama ekip kuyruğunda duruyor: Claim ile alınabilir
        var talep = Talep(ticketId);
        Assert.Null(talep.AssigneeId);
        Assert.Equal(ekipId, talep.AssignedTeamId);

        // Geçmişe "atamasız" kaydı düştü
        var gecmis = Gecmis(ticketId).Where(h => h.Field == "Atanan").ToList();
        Assert.NotEmpty(gecmis);
        Assert.Equal(ad, gecmis[^1].OldValue);
        Assert.Equal("Atanmadı", gecmis[^1].NewValue);

        // Yönetici sessizce bırakılmadığını görüyor
        var html = await admin.GetHtmlAsync("/Users");
        Assert.Contains("atamasız bırakıldı", html);
    }

    [Fact]
    public async Task Pasiflestirmede_acik_talepler_birakilir_ve_atanabilir_kalir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (id, _, ad) = await PersonelOlusturAsync(admin, "pasif-talep");

        var ticketId = AcikTalepAc("Pasifleştirme testi", id, teamId: 1);
        var slaOnce = Talep(ticketId).SlaDueAt;
        var ilkYanitOnce = Talep(ticketId).FirstResponseDueAt;

        var r = await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", id.ToString()), ("isActive", "false"));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var talep = Talep(ticketId);
        Assert.Null(talep.AssigneeId);                      // atama bırakıldı
        Assert.Equal(1, talep.AssignedTeamId);              // ekip kuyruğu korundu
        Assert.Equal(TicketStatus.InProgress, talep.Status);

        // SLA sayacı bozulmadı
        Assert.Equal(slaOnce, talep.SlaDueAt);
        Assert.Equal(ilkYanitOnce, talep.FirstResponseDueAt);
        Assert.False(talep.IsSlaBreached);

        // Geçmişe kayıt (SDS-274 düzeltmesi)
        var gecmis = Gecmis(ticketId).Where(h => h.Field == "Atanan").ToList();
        Assert.NotEmpty(gecmis);
        Assert.Equal(ad, gecmis[^1].OldValue);
        Assert.Equal("Atanmadı", gecmis[^1].NewValue);

        // Atamasız listede görünüyor: tekrar atanabilir
        var liste = await admin.GetHtmlAsync("/Tickets?status=InProgress");
        Assert.Contains("Pasifleştirme testi", liste);

        // Denetim kaydı
        Assert.NotEmpty(_factory.Query(db => db.AuditLogs
            .Where(a => a.Action == AuditAction.InactiveUserTicketsReleased).ToList()));
    }

    // İKİ YOLUN ÇAKIŞMASI: aynı kaydetmede hem pasifleştirme hem ekip
    // değişikliği. UsersController'daki sıra (if ShouldRelease / else if
    // RequiresReassignment) gereği PASİFLEŞTİRME kazanır ve bu tutarlıdır:
    // pasif bir hesabın talebi başkasına devredilmez, ekip kuyruğunda
    // atamasız bekler. Test bu sırayı sabitler.
    //
    // NOT: Bu testi ilk yazdığımda formdan IsActive alanını çıkarmıştım ve
    // talep başkasına devredildi sanıyordum. Sebep uygulama değil testti:
    // UserFormVm.IsActive varsayılanı true olduğu için eksik alan "aktif
    // kalsın" demek oluyor. Alan açıkça "false" gönderildiğinde kural
    // beklendiği gibi çalışıyor.
    [Fact]
    public async Task Pasiflestirme_ve_ekip_degisimi_ayni_kayitta_pasiflestirme_kazanir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (id, _, ad) = await PersonelOlusturAsync(admin, "cakisma", UserRole.Agent, ekipId: 1);
        var ticketId = AcikTalepAc("Çakışma testi", id, teamId: 1);

        // Tek kaydetmede: ekip kaldırılıyor VE hesap pasifleştiriliyor
        var r = await KullaniciKaydetAsync(admin, id, "cakisma", UserRole.Agent, ekipId: null, aktif: false);
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        // Hesap gerçekten pasifleşti
        Assert.False(_factory.Query(db => db.Users.AsNoTracking().First(u => u.Id == id).IsActive));

        var talep = Talep(ticketId);

        // Pasifleştirme kuralı uygulandı: talep ATAMASIZ, kimseye devredilmedi
        Assert.Null(talep.AssigneeId);
        Assert.Equal(1, talep.AssignedTeamId);          // ekip kuyruğunda bekliyor

        // Bırakma denetim kaydı VAR, transfer kaydı YOK
        var kayitlar = _factory.Query(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.Detail != null && a.Detail.Contains(ad))
            .Select(a => a.Action).ToList());
        Assert.Contains(AuditAction.InactiveUserTicketsReleased, kayitlar);
        Assert.DoesNotContain(AuditAction.DepartmentTransferReassigned, kayitlar);

        // Zaman çizelgesinde tek "Atanan" kaydı: iki kural birden çalışıp
        // çift kayıt üretmedi
        var gecmis = Gecmis(ticketId).Where(h => h.Field == "Atanan").ToList();
        Assert.Single(gecmis);
        Assert.Equal(ad, gecmis[0].OldValue);
        Assert.Equal("Atanmadı", gecmis[0].NewValue);

        // Yöneticiye pasifleştirme mesajı gösterildi (transfer mesajı değil)
        var html = await admin.GetHtmlAsync("/Users");
        Assert.Contains("pasifleştirildi", html);
        Assert.DoesNotContain("yeniden atandı", html);
    }

    [Fact]
    public async Task Ilk_kez_ekibe_katilma_atamalari_bozmaz()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Ekibi olmayan personel
        var (id, _, _) = await PersonelOlusturAsync(admin, "ilk-ekip", UserRole.Agent, ekipId: null);
        var ticketId = AcikTalepAc("İlk ekip testi", id, teamId: null);

        // İlk kez ekibe katılıyor (eski ekip yok): kural yeniden atama istemiyor
        var r = await KullaniciKaydetAsync(admin, id, "ilk-ekip", UserRole.Agent, ekipId: 1, aktif: true);
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        // Atama korundu
        Assert.Equal(id, Talep(ticketId).AssigneeId);
        Assert.DoesNotContain(Gecmis(ticketId), h => h.Field == "Atanan");
    }
}
