using System.Net;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// GİRİŞ + OTP AKIŞI: şifre → kanal seçimi → kod → rol bazlı yönlendirme
public class LoginOtpFlowTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public LoginOtpFlowTests(ServiceDeskFactory factory) => _f = factory;

    public static IEnumerable<object[]> Roller() => new[]
    {
        new object[] { "Admin" },
        new object[] { "Agent" },
        new object[] { "User" }
    };

    private static TestAccount Hesap(string rol) => rol switch
    {
        "Admin" => ServiceDeskFactory.Admin,
        "Agent" => ServiceDeskFactory.Agent,
        _ => ServiceDeskFactory.User
    };

    [Theory]
    [MemberData(nameof(Roller))]
    public async Task Sifre_kanal_ve_kod_ile_giris_rolun_sayfasina_yonlendirir(string rol)
    {
        var hesap = Hesap(rol);

        // Adımların her biri ve son yönlendirme LoginAsync içinde doğrulanır
        using var browser = await TestBrowser.LoginAsync(_f, hesap);

        var anaSayfa = hesap.Role == UserRole.User ? "/Portal" : "/Dashboard";
        var res = await browser.Client.GetAsync(anaSayfa);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Yanlis_sifre_kod_adimina_gecirmez()
    {
        using var browser = TestBrowser.Anonymous(_f);

        var res = await browser.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", ServiceDeskFactory.User.Email), ("Password", "yanlis-sifre"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);   // form hata mesajıyla yeniden gösterilir
        Assert.Contains("hatalı", WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));

        var kanal = await browser.Client.GetAsync("/Account/OtpChannel");
        Assert.Equal("/Account/Login", kanal.Location());
    }

    [Fact]
    public async Task Yanlis_kod_girisi_tamamlamaz()
    {
        using var browser = TestBrowser.Anonymous(_f);
        var hesap = ServiceDeskFactory.User;

        await browser.PostFormAsync("/Account/Login", "/Account/Login", ("Email", hesap.Email), ("Password", ServiceDeskFactory.Password));
        await browser.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));

        var dogruKod = _f.Sms.LastCodeFor(hesap.Phone);
        var yanlisKod = dogruKod == "000000" ? "111111" : "000000";

        var res = await browser.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", yanlisKod));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("Kod hatalı", WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));

        // Oturum açılmadı: portal giriş sayfasına yönlendirir
        var portal = await browser.Client.GetAsync("/Portal");
        Assert.Equal("/Account/Login", portal.Location());
    }

    [Fact]
    public async Task Sifre_dogrulanmadan_kod_sayfasi_acilmaz()
    {
        using var browser = TestBrowser.Anonymous(_f);

        var res = await browser.Client.GetAsync("/Account/OtpVerify");

        Assert.Equal("/Account/Login", res.Location());
    }

    [Fact]
    public async Task Giris_sonrasi_donus_adresine_gidilir()
    {
        using var browser = TestBrowser.Anonymous(_f);
        var hesap = ServiceDeskFactory.User;

        await browser.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", hesap.Email), ("Password", ServiceDeskFactory.Password), ("ReturnUrl", "/Knowledge"));
        await browser.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));
        var res = await browser.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", _f.Sms.LastCodeFor(hesap.Phone)!));

        Assert.Equal("/Knowledge", res.Location());
    }

    [Fact]
    public async Task Cikis_yapinca_oturum_kapanir()
    {
        using var browser = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var res = await browser.PostFormAsync("/Account/Logout");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);

        var portal = await browser.Client.GetAsync("/Portal");
        Assert.Equal("/Account/Login", portal.Location());
    }
}
