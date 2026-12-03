using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// CANLI ORTAM (Production) OTOMATİK DOĞRULAMASI
//
// Uygulama gerçek Program.cs ile, ASPNETCORE_ENVIRONMENT=Production olarak
// (appsettings.Production.json yüklenerek) ayağa kalkar. Doğrulananlar:
//   • DevLogin kapalı: belirteçli de belirteçsiz de 404 (adresin varlığı bile anlaşılmaz)
//   • Giriş sayfasında geliştirme kutusu, kod ekranında demo kod YOK
//   • DevDataSeeder çalışmadı: demo hesap / örnek talep yok
//   • Güvenlik başlıkları ve canlıya özgü CSP (upgrade-insecure-requests)
//   • /health çalışıyor
//
// Bağlantı dizesi gerçek bir SQL Server'ı göstermez: testte veritabanı yine
// bellekte SQLite. Değer yalnızca ProductionReadiness ön kontrolünü geçmek için.
public class CanliOrtamFactory : ServiceDeskFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=tcp:qa-test,1433;Database=ServiceDeskQa;");
        // Test istemcisi "localhost" adıyla gelir; canlı dosyadaki alan adı yerine
        builder.UseSetting("AllowedHosts", "localhost");
        builder.UseSetting("FileLogging:Enabled", "false");
    }
}

public class CanliOrtamTests : IClassFixture<CanliOrtamFactory>
{
    private readonly CanliOrtamFactory _f;

    public CanliOrtamTests(CanliOrtamFactory factory) => _f = factory;

    [Fact]
    public void Ortam_gercekten_Production()
    {
        var env = (Microsoft.AspNetCore.Hosting.IWebHostEnvironment)_f.Services
            .GetService(typeof(Microsoft.AspNetCore.Hosting.IWebHostEnvironment))!;
        Assert.Equal("Production", env.EnvironmentName);
    }

    [Fact]
    public async Task DevLogin_belirtecsiz_istekte_404_doner()
    {
        using var b = TestBrowser.Anonymous(_f);
        var r = await b.Client.PostAsync("/Account/DevLogin",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["email"] = "admin@servicedesk.local" }));
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Theory]
    [InlineData("admin@servicedesk.local")]
    [InlineData("agent@servicedesk.local")]
    [InlineData("user@servicedesk.local")]
    [InlineData("admin@test.local")]
    public async Task DevLogin_belirtecli_istekte_de_404_doner_ve_oturum_acmaz(string eposta)
    {
        using var b = TestBrowser.Anonymous(_f);
        var r = await b.PostFormAsync("/Account/DevLogin", "/Account/Login", ("email", eposta));
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);

        // Oturum açılmadı
        var panel = await b.Client.GetAsync("/Dashboard");
        Assert.Equal("/Account/Login", panel.Location());
    }

    [Fact]
    public async Task Giris_sayfasinda_gelistirme_kutusu_yoktur()
    {
        using var b = TestBrowser.Anonymous(_f);
        var html = await b.GetHtmlAsync("/Account/Login");
        Assert.DoesNotContain("/Account/DevLogin", html);
        Assert.DoesNotContain("value=\"admin@servicedesk.local\"", html);
        Assert.DoesNotContain("dev-box", html);
    }

    [Fact]
    public async Task Kod_ekraninda_demo_kod_gosterilmez()
    {
        using var b = TestBrowser.Anonymous(_f);
        await b.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", ServiceDeskFactory.User.Email), ("Password", ServiceDeskFactory.Password));
        await b.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));

        var kod = _f.Sms.LastCodeFor(ServiceDeskFactory.User.Phone)!;
        var html = await b.GetHtmlAsync("/Account/OtpVerify");
        Assert.DoesNotContain(kod, html);
    }

    [Fact]
    public void Ornek_veri_uretilmedi()
    {
        // DevDataSeeder'ın hesapları (…@servicedesk.local) ve 18 örnek talebi yok;
        // yalnızca test fabrikasının kendi 4 hesabı ve 1 talebi var
        Assert.Equal(0, _f.Query(db => db.Users.Count(u => u.Email.EndsWith("@servicedesk.local"))));
        Assert.Equal(1, _f.Query(db => db.Tickets.IgnoreQueryFilters().Count()));
    }

    [Fact]
    public async Task Gercek_giris_akisi_calisir()
    {
        using var b = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        Assert.Equal(HttpStatusCode.OK, (await b.Client.GetAsync("/Dashboard")).StatusCode);
    }

    [Fact]
    public async Task Canli_CSP_guvensiz_istekleri_httpsye_yukseltir()
    {
        using var b = TestBrowser.Anonymous(_f);
        var r = await b.Client.GetAsync("/Account/Login");
        var csp = r.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("upgrade-insecure-requests", csp);
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Oturum_cerezi_guvenli_ve_HttpOnly()
    {
        using var b = TestBrowser.Anonymous(_f);

        // Çerez giriş sayfası açılırken ya da şifre adımında yazılabilir: ikisine de bakılır
        var sayfa = await b.Client.GetAsync("/Account/Login");
        var token = System.Text.RegularExpressions.Regex.Match(QaOrtak.Ham(sayfa),
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var r = await b.Client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = ServiceDeskFactory.User.Email,
            ["Password"] = ServiceDeskFactory.Password,
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token)
        }));
        Assert.Equal("/Account/OtpChannel", r.Location());

        var tumu = new[] { sayfa, r }
            .SelectMany(x => x.Headers.TryGetValues("Set-Cookie", out var v) ? v : Array.Empty<string>());
        var cerez = tumu.FirstOrDefault(c => c.StartsWith(".ServiceDesk.Session"));
        Assert.NotNull(cerez);
        Assert.Contains("secure", cerez!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cerez, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cerez, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Bilinmeyen_adres_Turkce_404_sayfasi_doner_ayrinti_sizdirmaz()
    {
        using var b = TestBrowser.Anonymous(_f);
        var r = await b.Client.GetAsync("/BoyleBirSayfaYok/Gercekten");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        var html = QaOrtak.Cozulmus(r);
        Assert.Contains("Kayıt bulunamadı", html);
        Assert.DoesNotContain("Exception", html);
        Assert.DoesNotContain("StackTrace", html);
    }

    [Fact]
    public async Task Health_ucu_veritabani_baglantisini_bildirir()
    {
        using var b = TestBrowser.Anonymous(_f);
        var r = await b.Client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("databaseConnected").GetBoolean());
        Assert.Equal("Production", json.RootElement.GetProperty("environment").GetString());

        // Testte veritabanı EnsureCreated ile kurulur (migration geçmişi yok):
        // canlı ortamda migration kontrolü yapılır ve bekleyenler raporlanır
        var durum = json.RootElement.GetProperty("status").GetString();
        Assert.Contains(durum, new[] { "Healthy", "Degraded" });
        Assert.True(json.RootElement.GetProperty("migrations").GetProperty("checked").GetBoolean());

        // Gizli bilgi sızmaz
        var ham = json.RootElement.GetRawText();
        Assert.DoesNotContain("qa-test", ham);
        Assert.DoesNotContain("Server=", ham);
    }
}

// Testing ortamındaki /health (fabrika varsayılanı)
public class HealthUcuTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public HealthUcuTests(ServiceDeskFactory factory) => _f = factory;

    [Fact]
    public async Task Health_giris_gerektirmez_ve_Healthy_doner()
    {
        using var b = TestBrowser.Anonymous(_f);
        var r = await b.Client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/json", r.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", r.Headers.CacheControl?.ToString() ?? string.Join(",", r.Headers.GetValues("Cache-Control")));

        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", json.RootElement.GetProperty("status").GetString());
        Assert.True(json.RootElement.GetProperty("databaseConnected").GetBoolean());
    }
}
