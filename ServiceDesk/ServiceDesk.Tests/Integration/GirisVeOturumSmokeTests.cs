using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// GİRİŞ VE OTURUM SMOKE TESTLERİ (haftalık görev listesi)
//
//   ✓ Hatalı şifre kilidi (15 dk'da 5 hata → doğru şifre de kabul edilmez)
//   ✓ OTP yeniden gönder sınırı: bir girişte en fazla 4 kod
//   ✓ Hatalı kod sınırı (5)          → KalanUatSenaryolariTests.G03
//   ✓ Oturum zaman aşımı uyarısı      → KalanUatSenaryolariTests.G09
//   ✓ 8 saatlik mutlak oturum süresi
//   ✓ Eşzamanlı oturum sınırı (MaxConcurrentSessions = 1)
//   ✓ Yöneticinin zorla çıkarması (ForceLogout)
//   ✓ Ayarların teslim edilen değerleri (sözleşme testi)
public class GirisVeOturumSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public GirisVeOturumSmokeTests(ServiceDeskFactory factory) => _f = factory;

    private AuthSettings Auth => _f.Services.GetRequiredService<IOptions<AuthSettings>>().Value;

    // ───── Ayar sözleşmesi ───────────────────────────────────────────────
    // Değerler appsettings.json'dan gelir. Biri yanlışlıkla değiştirirse
    // (ör. MaxConcurrentSessions 5 yapılırsa) test kırılır ve belge / sunum
    // ile uygulama ayrışmaz.
    [Fact]
    public void Oturum_ve_OTP_ayarlari_teslim_edilen_degerlerdedir()
    {
        Assert.Equal(30, Auth.IdleTimeoutMinutes);
        Assert.Equal(8, Auth.AbsoluteTimeoutHours);
        Assert.Equal(120, Auth.WarningBeforeSeconds);
        Assert.Equal(4, Auth.OtpMaxSends);
        Assert.Equal(5, Auth.OtpMaxAttempts);
        Assert.Equal(30, Auth.OtpResendCooldownSeconds);
        Assert.Equal(1, Auth.MaxConcurrentSessions);
        Assert.Equal(5, Auth.PasswordHistoryCount);
        Assert.Equal(90, Auth.PasswordMaxAgeDays);
        Assert.Equal(1, Auth.PasswordResetHours);
        Assert.Equal(5, LoginAuditService.MaxFailedAttempts);
        Assert.Equal(TimeSpan.FromMinutes(15), LoginAuditService.Window);
    }

    // ───── Hatalı şifre kilidi ───────────────────────────────────────────

    [Fact]
    public async Task Bes_hatali_sifreden_sonra_dogru_sifre_de_kabul_edilmez()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        using var b = TestBrowser.Anonymous(_f);

        for (var i = 1; i <= LoginAuditService.MaxFailedAttempts; i++)
        {
            var hatali = await b.PostFormAsync("/Account/Login", "/Account/Login",
                ("Email", hesap.Email), ("Password", "Yanlis.Sifre." + i));
            Assert.Equal(HttpStatusCode.OK, hatali.StatusCode);
            Assert.Contains("E-posta veya şifre hatalı", QaOrtak.Cozulmus(hatali));
        }

        // Doğru şifre: kilit devrede, kod adımına geçilmez
        var r = await b.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", hesap.Email), ("Password", ServiceDeskFactory.Password));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Çok fazla başarısız deneme", QaOrtak.Cozulmus(r));

        // Kilit e-posta adresine bağlıdır: başka tarayıcıdan da aynı sonuç
        using var baska = TestBrowser.Anonymous(_f);
        r = await baska.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", hesap.Email), ("Password", ServiceDeskFactory.Password));
        Assert.NotEqual("/Account/OtpChannel", r.Location());

        // Denetim izinde LockedOut kaydı var
        Assert.True(_f.Query(db => db.LoginAttempts.Any(l => l.Email == hesap.Email && l.Result == LoginResult.LockedOut)));
    }

    [Fact]
    public async Task Kilit_diger_hesaplari_etkilemez()
    {
        var kilitli = QaOrtak.YeniHesap(_f, UserRole.User);
        var diger = QaOrtak.YeniHesap(_f, UserRole.User);
        using var b = TestBrowser.Anonymous(_f);

        for (var i = 0; i < LoginAuditService.MaxFailedAttempts; i++)
            await b.PostFormAsync("/Account/Login", "/Account/Login",
                ("Email", kilitli.Email), ("Password", "Yanlis.Sifre.1"));

        var r = await b.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", diger.Email), ("Password", ServiceDeskFactory.Password));
        Assert.Equal("/Account/OtpChannel", r.Location());
    }

    // ───── 8 saatlik mutlak süre: değer sözleşmede; mekanizma aşağıda ─────

    // ───── Eşzamanlı oturum ──────────────────────────────────────────────

    [Fact]
    public async Task Ikinci_giris_ilk_oturumu_dusurur()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);

        using var ilk = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);
        Assert.Equal(HttpStatusCode.OK, (await ilk.Client.GetAsync("/Portal")).StatusCode);

        using var ikinci = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        // İlk tarayıcı bir sonraki isteğinde giriş ekranına, gerekçesiyle
        var r = await ilk.Client.GetAsync("/Portal");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Account/Login", r.Location());
        Assert.Contains("reason=concurrent", QaOrtak.Hedef(r));

        // İkinci (yeni) oturum çalışıyor
        Assert.Equal(HttpStatusCode.OK, (await ikinci.Client.GetAsync("/Portal")).StatusCode);

        // DB'de bu hesap için tek oturum kaydı kaldı
        var id = _f.UserIdOf(hesap);
        Assert.Equal(1, _f.Query(db => db.UserActiveSessions.Count(s => s.UserId == id)));
    }

    // ───── Zorla çıkış ───────────────────────────────────────────────────

    [Fact]
    public async Task Yonetici_zorla_cikis_yapinca_kullanici_bir_sonraki_istekte_duser()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.Agent);
        using var hedef = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);
        Assert.Equal(HttpStatusCode.OK, (await hedef.Client.GetAsync("/Dashboard")).StatusCode);

        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var id = _f.UserIdOf(hesap);
        var r = await admin.PostFormAsync("/Users/ForceLogout", ("id", id.ToString()));
        Assert.Equal($"/Users/Edit/{id}", r.Location());

        var sonraki = await hedef.Client.GetAsync("/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, sonraki.StatusCode);
        Assert.Equal("/Account/Login", sonraki.Location());

        // Hesap pasifleşmedi: yeniden giriş yapabilir
        using var tekrar = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);
        Assert.Equal(HttpStatusCode.OK, (await tekrar.Client.GetAsync("/Dashboard")).StatusCode);

        // Denetim kaydı
        Assert.True(_f.Query(db => db.AuditLogs.Any(a => a.Action == AuditAction.ForceLogout)));
    }

    [Fact]
    public async Task Destek_personeli_zorla_cikis_yapamaz()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        using var hedef = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var r = await agent.PostFormAsync("/Users/ForceLogout", ("id", _f.UserIdOf(hesap).ToString()));
        Assert.NotEqual($"/Users/Edit/{_f.UserIdOf(hesap)}", r.Location());

        // Hedefin oturumu açık kaldı
        Assert.Equal(HttpStatusCode.OK, (await hedef.Client.GetAsync("/Portal")).StatusCode);
    }
}

// ───── OTP yeniden gönder sınırı ──────────────────────────────────────────
// Bekleme süresi (30 sn) testte sıfırlanır: aksi hâlde 4 gönderim 90 sn sürerdi.
// Sınırın kendisi (OtpMaxSends = 4) appsettings.json'daki değerdir.
public class OtpBeklemesizFactory : ServiceDeskFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Auth:OtpResendCooldownSeconds", "0");
    }
}

public class OtpGonderimSiniriTests : IClassFixture<OtpBeklemesizFactory>
{
    private readonly OtpBeklemesizFactory _f;

    public OtpGonderimSiniriTests(OtpBeklemesizFactory factory) => _f = factory;

    [Fact]
    public async Task Bir_giriste_en_fazla_dort_kod_gonderilir_besincide_giris_iptal_olur()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        var id = _f.UserIdOf(hesap);
        using var b = TestBrowser.Anonymous(_f);

        var r = await b.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", hesap.Email), ("Password", ServiceDeskFactory.Password));
        Assert.Equal("/Account/OtpChannel", r.Location());

        // 1. gönderim
        r = await b.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));
        Assert.Equal("/Account/OtpVerify", r.Location());

        // 2., 3., 4. gönderim
        for (var i = 2; i <= 4; i++)
        {
            r = await b.PostFormAsync("/Account/ResendOtp", "/Account/OtpVerify");
            Assert.Equal("/Account/OtpVerify", r.Location());
        }
        Assert.Equal(4, _f.Query(db => db.OtpDeliveryLogs.Count(l => l.UserId == id)));

        // 5. istek: kod GÖNDERİLMEZ, bekleyen giriş iptal edilir
        r = await b.PostFormAsync("/Account/ResendOtp", "/Account/OtpVerify");
        Assert.Equal("/Account/Login", r.Location());
        Assert.Equal(4, _f.Query(db => db.OtpDeliveryLogs.Count(l => l.UserId == id)));

        var giris = await b.GetHtmlAsync("/Account/Login");
        Assert.Contains("Çok fazla kod istendi", giris);

        // Kod ekranı artık açılmaz (şifre adımı yeniden gerekli)
        var kod = await b.Client.GetAsync("/Account/OtpVerify");
        Assert.Equal("/Account/Login", kod.Location());

        Assert.True(_f.Query(db => db.AuditLogs.Any(a => a.Action == AuditAction.OtpSendLimitExceeded)));
    }

    [Fact]
    public async Task Son_gonderilen_kod_ile_giris_tamamlanir()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        using var b = TestBrowser.Anonymous(_f);

        await b.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", hesap.Email), ("Password", ServiceDeskFactory.Password));
        await b.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));
        var ilkKod = _f.Sms.LastCodeFor(hesap.Phone)!;

        await b.PostFormAsync("/Account/ResendOtp", "/Account/OtpVerify");
        var sonKod = _f.Sms.LastCodeFor(hesap.Phone)!;

        // Eski kod geçersiz (yeni kod öncekinin yerini alır) — kodlar
        // rastgele olduğundan çok küçük bir olasılıkla aynı çıkabilir
        if (ilkKod != sonKod)
        {
            var eski = await b.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", ilkKod));
            Assert.NotEqual("/Portal", eski.Location());
        }

        var r = await b.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", sonKod));
        Assert.Equal("/Portal", r.Location());
    }
}

// ───── Mutlak oturum süresi ───────────────────────────────────────────────
// Gerçek değer 8 saat (sözleşme testi yukarıda). Mekanizmayı 8 saat beklemeden
// denemek için süre 0'a çekilir: girişten hemen sonraki ilk istekte bile
// "girişten bu yana geçen süre > 0" olduğu için oturum kapanmalı.
public class MutlakSureSifirFactory : ServiceDeskFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Auth:AbsoluteTimeoutHours", "0");
    }
}

public class MutlakOturumSuresiTests : IClassFixture<MutlakSureSifirFactory>
{
    private readonly MutlakSureSifirFactory _f;

    public MutlakOturumSuresiTests(MutlakSureSifirFactory factory) => _f = factory;

    [Fact]
    public async Task Mutlak_sure_dolunca_islem_yapilsa_bile_oturum_kapanir()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.Agent);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        var r = await b.Client.GetAsync("/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Account/Login", r.Location());
        Assert.Contains("reason=expired", QaOrtak.Hedef(r));

        // Giriş ekranı kullanıcıya nedenini söyler
        var giris = await b.GetHtmlAsync(QaOrtak.Hedef(r));
        Assert.Contains("zaman aşımına uğradı", giris);
    }
}
