using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// ───── UYGUNSUZLUK AKIŞI SMOKE TESTİ (SDS-266) ───────────────────────────────
//
// Akış uçtan uca gerçek HTTP istekleriyle koşulur:
//   kayıt aç → sorumlu ata → kanıt yükle → kapat → etkinlik doğrulama
//
// Amaç: NonconformityPolicy / NonconformityClosure kurallarının yalnızca
// servis katmanında değil EKRANDAN gelen istekte de zorunlu tutulduğunu
// kanıtlamak. Birim testleri (NonconformityClosureTests) kuralların kendisini
// ölçüyor; burada controller'ın onları gerçekten çağırdığı ve kuralı
// atlatmanın mümkün olmadığı doğrulanıyor.
public class NonconformityFlowTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;

    public NonconformityFlowTests(ServiceDeskFactory factory) => _factory = factory;

    private const string TokenSayfasi = "/Nonconformities";

    // Kaydı doğrudan veritabanında açar (akışın başlangıç noktası)
    private int KayitAc(string aciklama)
    {
        return _factory.Query(db =>
        {
            var n = new Nonconformity
            {
                Source = NonconformitySource.Manual,
                Status = NonconformityStatus.Open,
                Description = aciklama,
                DetectedAt = DateTime.UtcNow.AddDays(-3),
                DueAt = DateTime.UtcNow.AddDays(4)
            };
            db.Nonconformities.Add(n);
            db.SaveChanges();
            return n.Id;
        });
    }

    private Nonconformity Kayit(int id) =>
        _factory.Query(db => db.Nonconformities
            .IgnoreQueryFilters()
            .Include(n => n.Attachments)
            .AsNoTracking()
            .First(n => n.Id == id));

    private int GecerliKanitSayisi(int id) =>
        _factory.Query(db => db.NonconformityAttachments
            .IgnoreQueryFilters()
            .Where(a => a.NonconformityId == id && !a.IsDeleted)
            .ToList()
            .Count(a => a.IsServable));

    // ───── Tam akış ──────────────────────────────────────────────────────

    [Fact]
    public async Task Tam_akis_kayit_ac_sorumlu_ata_kanit_yukle_dogrula_kapat()
    {
        var id = KayitAc("Akış testi: yazıcı arızası tekrarlıyor (şğıİöçü)");

        var agentId = _factory.UserIdOf(ServiceDeskFactory.Agent);

        // ── 1. Destek personeli sorumlu atanır, kök neden + faaliyet yazılır ──
        using var agent = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Agent);

        var r = await agent.PostFormAsync("/Nonconformities/Update", TokenSayfasi,
            ("id", id.ToString()),
            ("rootCause", "Besleme silindiri aşınmış."),
            ("correctiveAction", "Silindir değiştirildi, altı aylık bakım planına eklendi."),
            ("responsibleId", agentId.ToString()),
            ("status", nameof(NonconformityStatus.InProgress)));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var kayit = Kayit(id);
        Assert.Equal(NonconformityStatus.InProgress, kayit.Status);
        Assert.Equal(agentId, kayit.ResponsibleId);
        Assert.NotNull(kayit.RootCause);

        // ── 2. Kanıt dosyası olmadan KAPATILAMAZ ──
        r = await agent.PostFormAsync("/Nonconformities/Update", TokenSayfasi,
            ("id", id.ToString()),
            ("rootCause", "Besleme silindiri aşınmış."),
            ("correctiveAction", "Silindir değiştirildi, altı aylık bakım planına eklendi."),
            ("responsibleId", agentId.ToString()),
            ("status", nameof(NonconformityStatus.Closed)));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        kayit = Kayit(id);
        Assert.NotEqual(NonconformityStatus.Closed, kayit.Status);   // durum donmuş
        Assert.Null(kayit.ClosedAt);

        // ── 3. Kanıt dosyası yüklenir ──
        r = await agent.PostMultipartAsync("/Nonconformities/Update", TokenSayfasi,
            new[]
            {
                ("id", id.ToString()),
                ("rootCause", "Besleme silindiri aşınmış."),
                ("correctiveAction", "Silindir değiştirildi, altı aylık bakım planına eklendi."),
                ("responsibleId", agentId.ToString()),
                ("status", nameof(NonconformityStatus.InProgress))
            },
            ("files", "kanit.png", TestBrowser.PngBytes(), "image/png"));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);
        Assert.True(GecerliKanitSayisi(id) >= 1, "Kanıt dosyası kaydedilmedi");

        // ── 4. Etkinlik doğrulamasını SORUMLU yapamaz ──
        r = await agent.PostFormAsync("/Nonconformities/Update", TokenSayfasi,
            ("id", id.ToString()),
            ("rootCause", "Besleme silindiri aşınmış."),
            ("correctiveAction", "Silindir değiştirildi, altı aylık bakım planına eklendi."),
            ("responsibleId", agentId.ToString()),
            ("effectivenessVerified", "true"),
            ("verificationNote", "Üç ayda tekrar arıza kaydı açılmadı."),
            ("status", nameof(NonconformityStatus.Closed)));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        kayit = Kayit(id);
        Assert.NotEqual(NonconformityStatus.Closed, kayit.Status);
        Assert.Null(kayit.VerifiedById);          // doğrulama yazılmadı
        Assert.NotEqual(true, kayit.EffectivenessVerified);

        // ── 5. BAŞKA personel (yönetici) doğrular ve kayıt kapanır ──
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var adminId = _factory.UserIdOf(ServiceDeskFactory.Admin);

        r = await admin.PostFormAsync("/Nonconformities/Update", TokenSayfasi,
            ("id", id.ToString()),
            ("rootCause", "Besleme silindiri aşınmış."),
            ("correctiveAction", "Silindir değiştirildi, altı aylık bakım planına eklendi."),
            ("responsibleId", agentId.ToString()),
            ("effectivenessVerified", "true"),
            ("verificationNote", "Önlemden sonraki üç ayda aynı kaynaklı kayıt açılmadı."),
            ("status", nameof(NonconformityStatus.Closed)));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        kayit = Kayit(id);
        Assert.Equal(NonconformityStatus.Closed, kayit.Status);
        Assert.NotNull(kayit.ClosedAt);
        Assert.True(kayit.EffectivenessVerified);
        Assert.Equal(adminId, kayit.VerifiedById);           // ayrı göz
        Assert.NotNull(kayit.VerifiedAt);
        Assert.Contains("üç ayda", kayit.VerificationNote!);  // not kayda geçti (md. 10.2.2)
    }

    // ───── Kapanış şartları tek tek ─────────────────────────────────────

    [Theory]
    // kökNeden, faaliyet, doğrulama, kanıt → kapanmamalı
    [InlineData(false, true, true, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    public async Task Eksik_sart_varsa_kapanmaz_ve_girilen_alanlar_korunur(
        bool kokNeden, bool faaliyet, bool dogrulama, bool kanit)
    {
        var id = KayitAc("Kapanış şartı testi");
        var agentId = _factory.UserIdOf(ServiceDeskFactory.Agent);

        // Sorumlu agent; doğrulamayı admin yapacak (ayrı göz kuralı)
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        if (kanit)
        {
            await admin.PostMultipartAsync("/Nonconformities/Update", TokenSayfasi,
                new[]
                {
                    ("id", id.ToString()),
                    ("responsibleId", agentId.ToString()),
                    ("status", nameof(NonconformityStatus.InProgress))
                },
                ("files", "kanit.png", TestBrowser.PngBytes(), "image/png"));
        }

        var alanlar = new List<(string, string)>
        {
            ("id", id.ToString()),
            ("responsibleId", agentId.ToString()),
            ("status", nameof(NonconformityStatus.Closed))
        };
        if (kokNeden) alanlar.Add(("rootCause", "Kök neden yazıldı."));
        if (faaliyet) alanlar.Add(("correctiveAction", "Faaliyet yazıldı."));
        if (dogrulama)
        {
            alanlar.Add(("effectivenessVerified", "true"));
            alanlar.Add(("verificationNote", "Doğrulama notu."));
        }

        var r = await admin.PostFormAsync("/Nonconformities/Update", TokenSayfasi, alanlar.ToArray());
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var kayit = Kayit(id);
        Assert.NotEqual(NonconformityStatus.Closed, kayit.Status);
        Assert.Null(kayit.ClosedAt);

        // Kullanıcının yazdığı alanlar KAYBOLMAZ: formu baştan doldurmak
        // zorunda kalmasın (controller'daki davranış)
        if (kokNeden) Assert.Equal("Kök neden yazıldı.", kayit.RootCause);
        if (faaliyet) Assert.Equal("Faaliyet yazıldı.", kayit.CorrectiveAction);
    }

    // Kapanmış kaydın kanıtı dondurulur (md. 7.5 denetim izi)
    [Fact]
    public async Task Kapanmis_kaydin_kaniti_kaldirilamaz()
    {
        var id = KayitAc("Kanıt dondurma testi");
        var agentId = _factory.UserIdOf(ServiceDeskFactory.Agent);

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        await admin.PostMultipartAsync("/Nonconformities/Update", TokenSayfasi,
            new[]
            {
                ("id", id.ToString()),
                ("rootCause", "Kök neden."),
                ("correctiveAction", "Faaliyet."),
                ("responsibleId", agentId.ToString()),
                ("effectivenessVerified", "true"),
                ("verificationNote", "Doğrulandı."),
                ("status", nameof(NonconformityStatus.Closed))
            },
            ("files", "kanit.png", TestBrowser.PngBytes(), "image/png"));

        var kayit = Kayit(id);
        Assert.Equal(NonconformityStatus.Closed, kayit.Status);

        var kanitId = _factory.Query(db => db.NonconformityAttachments
            .IgnoreQueryFilters()
            .First(a => a.NonconformityId == id).Id);

        var r = await admin.PostFormAsync("/Nonconformities/RemoveEvidence", TokenSayfasi,
            ("id", kanitId.ToString()));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var halaVar = _factory.Query(db => db.NonconformityAttachments
            .IgnoreQueryFilters().First(a => a.Id == kanitId));
        Assert.False(halaVar.IsDeleted, "Kapanmış kaydın kanıtı kaldırılabildi");
    }

    // ───── Yetki ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("/Nonconformities")]
    [InlineData("/Nonconformities?status=Open")]
    public async Task Son_kullanici_uygunsuzluk_ekranini_goremez(string url)
    {
        using var user = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.User);

        var res = await user.Client.GetAsync(url);

        Assert.NotEqual(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Son_kullanici_url_ile_uygunsuzluk_guncelleyemez()
    {
        var id = KayitAc("Yetki testi");

        using var user = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.User);

        // Son kullanıcı antiforgery belirtecini alabildiği bir sayfadan
        // (Profil) deniyor: engel yetki süzgecinde olmalı, belirteçte değil
        var r = await user.PostFormAsync("/Nonconformities/Update", "/Profile",
            ("id", id.ToString()),
            ("rootCause", "Yetkisiz deneme"),
            ("status", nameof(NonconformityStatus.Closed)));

        // AuthorizeRole yetkisiz rolü kullanıcının KENDİ alanına yönlendirir
        // (302 → /Portal), uygunsuzluk listesine değil. Yani 302'nin kendisi
        // reddin göstergesi; önemli olan yönlendirmenin hedefi ve kaydın
        // değişmemiş olması.
        Assert.Equal("/Portal", r.Location());

        var kayit = Kayit(id);
        Assert.Null(kayit.RootCause);
        Assert.Equal(NonconformityStatus.Open, kayit.Status);
        Assert.Null(kayit.ClosedAt);
    }

    // ───── Termin hatırlatması (SDS-266) ────────────────────────────────
    //
    // NonconformityReminderTests zaman KURALINI (KindFor) ölçüyor. Burada
    // eksik kalan parça test ediliyor: RunOnceAsync gerçekten veritabanına
    // bildirim yazıyor mu ve ikinci turda tekrar yazmıyor mu.

    private NonconformityReminderService HatirlatmaServisi() =>
        new(_factory.Services.GetRequiredService<IServiceScopeFactory>(),
            _factory.Services.GetRequiredService<IOptions<QualitySettings>>(),
            _factory.Services.GetRequiredService<ILogger<NonconformityReminderService>>());

    [Fact]
    public async Task Termin_hatirlatmasi_bildirimi_veritabanina_yazar()
    {
        var agentId = _factory.UserIdOf(ServiceDeskFactory.Agent);

        // Termini 6 saat sonra olan, sorumlusu atanmış açık kayıt:
        // Quality:ReminderBeforeHours = 48 penceresinin içinde
        var id = _factory.Query(db =>
        {
            var n = new Nonconformity
            {
                Source = NonconformitySource.Manual,
                Status = NonconformityStatus.InProgress,
                Description = "Termin hatırlatma testi",
                ResponsibleId = agentId,
                DetectedAt = DateTime.UtcNow.AddDays(-2),
                DueAt = DateTime.UtcNow.AddHours(6)
            };
            db.Nonconformities.Add(n);
            db.SaveChanges();
            return n.Id;
        });

        // NotificationService.Queue tek çağrıda birden fazla KANAL kaydı
        // yazabiliyor (uygulama içi + e-posta kuyruğu). Kullanıcının gerçekten
        // gördüğü kayıt uygulama içi olan, onu sayıyoruz.
        int UygulamaIciBildirim() => _factory.Query(db => db.Notifications
            .Count(x => x.RecipientId == agentId
                        && x.Type == NotificationType.NonconformityDueReminder
                        && x.Channel == NotificationChannel.InApp));

        var onceki = UygulamaIciBildirim();

        var servis = HatirlatmaServisi();
        var kuyrukta = await servis.RunOnceAsync();

        Assert.True(kuyrukta >= 1, "Hatırlatma kuyruğa alınmadı");
        Assert.Equal(onceki + 1, UygulamaIciBildirim());

        // Bildirimin içeriği kaydı işaret ediyor olmalı
        var bildirim = _factory.Query(db => db.Notifications
            .Where(x => x.RecipientId == agentId
                        && x.Type == NotificationType.NonconformityDueReminder
                        && x.Channel == NotificationChannel.InApp)
            .OrderByDescending(x => x.Id)
            .First());
        Assert.False(string.IsNullOrWhiteSpace(bildirim.Title));
        Assert.False(string.IsNullOrWhiteSpace(bildirim.Message));

        // Kayıt işaretlendi: ReminderSentAt yazıldı
        var kayit = Kayit(id);
        Assert.NotNull(kayit.ReminderSentAt);

        // ── İkinci tur aynı aşama için TEKRAR göndermez ──
        var ikinciTur = UygulamaIciBildirim();
        var tekrar = await servis.RunOnceAsync();

        Assert.Equal(0, tekrar);
        Assert.Equal(ikinciTur, UygulamaIciBildirim());
    }

    [Fact]
    public async Task Kapanmis_kayit_icin_hatirlatma_gitmez()
    {
        var agentId = _factory.UserIdOf(ServiceDeskFactory.Agent);

        _factory.Query(db =>
        {
            db.Nonconformities.Add(new Nonconformity
            {
                Source = NonconformitySource.Manual,
                Status = NonconformityStatus.Closed,
                Description = "Kapanmış kayıt hatırlatma testi",
                ResponsibleId = agentId,
                RootCause = "Kök neden",
                CorrectiveAction = "Faaliyet",
                DetectedAt = DateTime.UtcNow.AddDays(-5),
                DueAt = DateTime.UtcNow.AddHours(2),
                ClosedAt = DateTime.UtcNow.AddDays(-1)
            });
            return db.SaveChanges();
        });

        var kapanmisKayitSayisi = _factory.Query(db => db.Nonconformities
            .IgnoreQueryFilters()
            .Count(n => n.Status == NonconformityStatus.Closed
                        && n.Description == "Kapanmış kayıt hatırlatma testi"));
        Assert.Equal(1, kapanmisKayitSayisi);

        var servis = HatirlatmaServisi();
        await servis.RunOnceAsync();   // açık kayıtlar varsa onlar gider

        // Kapanmış kayıt işaretlenmemiş olmalı: hatırlatma hiç değerlendirilmedi
        var kapanmis = _factory.Query(db => db.Nonconformities
            .IgnoreQueryFilters()
            .First(n => n.Description == "Kapanmış kayıt hatırlatma testi"));
        Assert.Null(kapanmis.ReminderSentAt);
    }

    [Fact]
    public async Task Sorumlusu_olmayan_kayit_yoneticiye_hatirlatilir()
    {
        var adminId = _factory.UserIdOf(ServiceDeskFactory.Admin);

        _factory.Query(db =>
        {
            db.Nonconformities.Add(new Nonconformity
            {
                Source = NonconformitySource.Manual,
                Status = NonconformityStatus.Open,
                Description = "Sorumlusuz kayıt hatırlatma testi",
                ResponsibleId = null,
                DetectedAt = DateTime.UtcNow.AddDays(-2),
                DueAt = DateTime.UtcNow.AddHours(3)
            });
            return db.SaveChanges();
        });

        int AdminBildirimi() => _factory.Query(db => db.Notifications
            .Count(x => x.RecipientId == adminId
                        && x.Type == NotificationType.NonconformityDueReminder
                        && x.Channel == NotificationChannel.InApp));

        var onceki = AdminBildirimi();

        var servis = HatirlatmaServisi();
        var kuyrukta = await servis.RunOnceAsync();

        Assert.True(kuyrukta >= 1);
        Assert.True(AdminBildirimi() > onceki, "Sorumlusu olmayan kayıt yöneticiye düşmedi");
    }

    [Fact]
    public async Task Oturum_acmamis_kullanici_uygunsuzluk_goremez()
    {
        using var anon = TestBrowser.Anonymous(_factory);

        var res = await anon.Client.GetAsync("/Nonconformities");

        Assert.NotEqual(HttpStatusCode.OK, res.StatusCode);
    }
}
