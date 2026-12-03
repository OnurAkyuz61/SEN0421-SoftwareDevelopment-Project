using System.Net;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// HESAP ŞİFRE POLİTİKASI SMOKE TESTLERİ (haftalık görev listesi)
//
//   ✓ Karmaşıklık kuralı (profilden şifre değişimi)
//   ✓ Son 5 şifre tekrar kullanılamaz → KalanUatSenaryolariTests.G10 (+ aşağıda profil yolu)
//   ✓ 90 gün sonunda zorunlu yenileme
//   ✓ İlk girişte şifre değiştirme (MustChangePassword)
//   ✓ Sıfırlama bağlantısının süresi (1 saat) ve tek kullanımlığı (G08)
public class SifrePolitikasiSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public SifrePolitikasiSmokeTests(ServiceDeskFactory factory) => _f = factory;

    private static (string, string)[] SifreFormu(string mevcut, string yeni, string tekrar) => new[]
    {
        ("Password.CurrentPassword", mevcut),
        ("Password.NewPassword", yeni),
        ("Password.ConfirmPassword", tekrar)
    };

    // ───── Karmaşıklık ───────────────────────────────────────────────────

    [Theory]
    [InlineData("kisa1!")]          // 8 karakterden kısa
    [InlineData("sadecekucuk1!")]   // büyük harf yok
    [InlineData("SADECEBUYUK1!")]   // küçük harf yok
    [InlineData("RakamYok.Sifre")]  // rakam yok
    [InlineData("OzelKarakter123")] // özel karakter yok
    public async Task Zayif_sifre_profilden_kaydedilemez(string zayif)
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);
        var onceki = _f.Query(db => db.Users.AsNoTracking().Single(u => u.Email == hesap.Email).PasswordHash);

        var r = await b.PostFormAsync("/Profile/ChangePassword", "/Profile",
            SifreFormu(ServiceDeskFactory.Password, zayif, zayif));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);  // form hatayla döndü
        Assert.Equal(onceki, _f.Query(db => db.Users.AsNoTracking().Single(u => u.Email == hesap.Email).PasswordHash));
    }

    [Fact]
    public async Task Guclu_sifre_kaydedilir_ve_yeni_sifreyle_giris_yapilir()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);
        const string yeni = "Yeni.Guclu.Sifre.2026";

        var r = await b.PostFormAsync("/Profile/ChangePassword", "/Profile",
            SifreFormu(ServiceDeskFactory.Password, yeni, yeni));
        Assert.Equal("/Profile", r.Location());

        using var yeniden = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, yeni);
        Assert.NotNull(yeniden);
    }

    [Fact]
    public async Task Mevcut_sifre_profilden_yeniden_konamaz()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        var r = await b.PostFormAsync("/Profile/ChangePassword", "/Profile",
            SifreFormu(ServiceDeskFactory.Password, ServiceDeskFactory.Password, ServiceDeskFactory.Password));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("tekrar kullanılamaz", QaOrtak.Cozulmus(r));
    }

    // ───── 90 gün ────────────────────────────────────────────────────────

    [Fact]
    public async Task Doksan_gunu_gecen_sifre_yenilenmeden_baska_sayfa_acilmaz()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User, sifreDegisim: DateTime.UtcNow.AddDays(-91));
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        foreach (var url in new[] { "/Portal", "/Portal/Create", "/Notifications" })
        {
            var r = await b.Client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Equal("/Profile", r.Location());
        }

        var profil = await b.GetHtmlAsync("/Profile");
        Assert.Contains("Şifrenizin süresi doldu (90 gün)", profil);

        // Yeni şifre belirlenince kilit kalkar ve kendi sayfasına döner
        const string yeni = "Yenilenen.Sifre.2026";
        var degis = await b.PostFormAsync("/Profile/ChangePassword", "/Profile",
            SifreFormu(ServiceDeskFactory.Password, yeni, yeni));
        Assert.Equal("/Portal", degis.Location());
        Assert.Equal(HttpStatusCode.OK, (await b.Client.GetAsync("/Portal")).StatusCode);
    }

    [Fact]
    public async Task Doksan_gunu_gecmeyen_sifre_engellenmez()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User, sifreDegisim: DateTime.UtcNow.AddDays(-89));
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);
        Assert.Equal(HttpStatusCode.OK, (await b.Client.GetAsync("/Portal")).StatusCode);
    }

    // ───── İlk giriş ─────────────────────────────────────────────────────

    [Fact]
    public async Task Ilk_giriste_sifre_degistirilmeden_panel_acilmaz()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.Agent, ilkGirisSifreDegistir: true);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        var r = await b.Client.GetAsync("/Dashboard");
        Assert.Equal("/Profile", r.Location());
        Assert.Contains("İlk girişte şifrenizi değiştirmeniz gerekiyor", await b.GetHtmlAsync("/Profile"));

        // JSON uçları da kilitli (403 + Türkçe mesaj), yalnızca okunmamış sayacı serbest
        var sayac = await b.Client.GetAsync("/Notifications/UnreadCount");
        Assert.Equal(HttpStatusCode.OK, sayac.StatusCode);

        const string yeni = "Ilk.Giris.Sifre.2026";
        var degis = await b.PostFormAsync("/Profile/ChangePassword", "/Profile",
            SifreFormu(ServiceDeskFactory.Password, yeni, yeni));
        Assert.Equal("/Dashboard", degis.Location());

        Assert.False(_f.Query(db => db.Users.AsNoTracking().Single(u => u.Email == hesap.Email).MustChangePassword));
        Assert.Equal(HttpStatusCode.OK, (await b.Client.GetAsync("/Dashboard")).StatusCode);
    }

    // ───── Sıfırlama bağlantısı süresi ───────────────────────────────────

    [Fact]
    public async Task Suresi_dolan_sifirlama_baglantisi_kabul_edilmez()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        using var anon = TestBrowser.Anonymous(_f);

        var r = await anon.PostFormAsync("/Account/ForgotPassword", "/Account/ForgotPassword", ("Email", hesap.Email));
        Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Redirect);

        var link = _f.Email.LinkTo(hesap.Email);
        Assert.False(string.IsNullOrEmpty(link), "Sıfırlama e-postası gönderilmedi");

        // Bağlantı 1 saat geçerli: süresi yeni dolmuş gibi işaretle
        var id = _f.UserIdOf(hesap);
        var bitis = _f.Query(db => db.PasswordResetTokens.AsNoTracking()
            .Where(t => t.UserId == id).OrderByDescending(t => t.Id).Select(t => new { t.CreatedAt, t.ExpiresAt }).First());
        Assert.InRange((bitis.ExpiresAt - bitis.CreatedAt).TotalMinutes, 59, 61);

        QaOrtak.Isle(_f, db =>
        {
            foreach (var token in db.PasswordResetTokens.Where(k => k.UserId == id))
                token.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        });

        var ac = await anon.Client.GetAsync(link);
        Assert.Equal(HttpStatusCode.Redirect, ac.StatusCode);
        Assert.Equal("/Account/ForgotPassword", ac.Location());
        Assert.Contains("süresi dolmuş", await anon.GetHtmlAsync("/Account/ForgotPassword"));
    }
}
