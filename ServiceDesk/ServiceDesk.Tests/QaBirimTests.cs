using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests;

// Bu haftaki QA değişikliklerinin saf (veritabanısız) birim testleri:
// CSP metni, /health kararı, canlı ortam ön kontrolü, hizmet kalemi kuralı,
// dosya günlüğü biçimi.
public class QaBirimTests
{
    // ───── CSP ───────────────────────────────────────────────────────────

    [Fact]
    public void CSP_betigi_yalnizca_kendi_sitesi_ve_nonce_ile_izin_verir()
    {
        var csp = SecurityHeaders.BuildCsp("abc-123_x", new SecurityHeadersSettings(), upgradeInsecure: false);
        var direktifler = csp.Split(';').Select(d => d.Trim()).ToList();

        Assert.Contains("script-src 'self' 'nonce-abc-123_x'", direktifler);
        Assert.Contains("object-src 'none'", direktifler);
        Assert.Contains("frame-ancestors 'none'", direktifler);
        Assert.Contains("base-uri 'self'", direktifler);
        Assert.Contains("form-action 'self'", direktifler);
        Assert.DoesNotContain(direktifler, d => d.StartsWith("script-src") && d.Contains("unsafe"));
        Assert.DoesNotContain("upgrade-insecure-requests", direktifler);

        // Google Fonts izinli (tema yazı tipi)
        Assert.Contains(direktifler, d => d.StartsWith("style-src") && d.Contains("https://fonts.googleapis.com"));
        Assert.Contains(direktifler, d => d.StartsWith("font-src") && d.Contains("https://fonts.gstatic.com"));
    }

    [Fact]
    public void CSP_canlida_https_yukseltmesi_ekler()
    {
        var csp = SecurityHeaders.BuildCsp("n", new SecurityHeadersSettings(), upgradeInsecure: true);
        Assert.EndsWith("upgrade-insecure-requests", csp);
    }

    // ───── /health kararı ────────────────────────────────────────────────

    [Theory]
    [InlineData(true, 0, "Healthy")]
    [InlineData(true, 3, "Degraded")]
    [InlineData(false, 0, "Unhealthy")]
    [InlineData(false, 5, "Unhealthy")]
    public void Health_durumu(bool baglanti, int bekleyen, string beklenen) =>
        Assert.Equal(beklenen, HealthEndpoint.Decide(baglanti, bekleyen));

    // ───── Canlı ortam ön kontrolü ───────────────────────────────────────

    private static IConfiguration Ayar(params (string Key, string? Value)[] degerler) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(degerler.Select(d => new KeyValuePair<string, string?>(d.Key, d.Value)))
            .Build();

    private static (string, string?)[] TamAyar => new (string, string?)[]
    {
        ("ConnectionStrings:DefaultConnection", "Server=sql.kurum.local;Database=ServiceDesk;User Id=sd;Password=x"),
        ("AllowedHosts", "servicedesk.kurum.edu.tr"),
        ("Messaging:Email:Mode", "Smtp"),
        ("Messaging:Email:Smtp:Host", "smtp.kurum.edu.tr"),
        ("Messaging:Email:PublicBaseUrl", "https://servicedesk.kurum.edu.tr"),
        ("Messaging:Sms:Provider", "Netgsm"),
        ("Messaging:WhatsApp:Provider", "Meta"),
        ("Uploads:Scanner:Provider", "ClamAV"),
    };

    [Fact]
    public void Tam_yapilandirmada_bulgu_yoktur()
    {
        Assert.Empty(ProductionReadiness.Check(Ayar(TamAyar)));
    }

    [Fact]
    public void Baglanti_dizesi_yoksa_hata_verir_ve_uygulama_acilmaz()
    {
        var ayar = Ayar(TamAyar.Where(a => a.Item1 != "ConnectionStrings:DefaultConnection").ToArray());
        var bulgular = ProductionReadiness.Check(ayar);
        Assert.Contains(bulgular, b => b.Level == ProductionReadiness.Severity.Error
                                       && b.Key == "ConnectionStrings:DefaultConnection");

        var log = LoggerFactory.Create(_ => { }).CreateLogger("test");
        Assert.Throws<InvalidOperationException>(() => ProductionReadiness.Enforce(ayar, log));
    }

    [Fact]
    public void LocalDB_canli_ortamda_hata_sayilir()
    {
        var ayar = TamAyar.Select(a => a.Item1 == "ConnectionStrings:DefaultConnection"
            ? (a.Item1, (string?)"Server=(localdb)\\MSSQLLocalDB;Database=X") : a).ToArray();
        Assert.Contains(ProductionReadiness.Check(Ayar(ayar)),
            b => b.Level == ProductionReadiness.Severity.Error);
    }

    [Theory]
    [InlineData("AllowedHosts", "*")]
    [InlineData("Messaging:Email:Mode", "Logging")]
    [InlineData("Messaging:Email:PublicBaseUrl", "https://localhost:7294")]
    [InlineData("Messaging:Email:PublicBaseUrl", "http://servicedesk.kurum.edu.tr")]
    [InlineData("Messaging:Sms:Provider", "Logging")]
    public void Eksik_ayar_uyari_olarak_raporlanir(string anahtar, string deger)
    {
        var ayar = TamAyar.Select(a => a.Item1 == anahtar ? (a.Item1, (string?)deger) : a).ToArray();
        var bulgular = ProductionReadiness.Check(Ayar(ayar));
        Assert.Contains(bulgular, b => b.Level == ProductionReadiness.Severity.Warning);
        Assert.DoesNotContain(bulgular, b => b.Level == ProductionReadiness.Severity.Error);
    }

    // ───── Hizmet kalemi kuralı ──────────────────────────────────────────

    [Fact]
    public void Hizmet_kalemi_kurali_nedeni_acikca_soyler()
    {
        Assert.Contains("bulunamadı", CatalogRules.ServiceItemError(null));

        var pasif = new ServiceItem { Name = "Eski hizmet", IsActive = false };
        Assert.Contains("\"Eski hizmet\" hizmeti artık kullanılmıyor", CatalogRules.ServiceItemError(pasif));

        var kategorisiPasif = new ServiceItem { Name = "VPN", IsActive = true, Category = new Category { Name = "Ağ", IsActive = false } };
        Assert.Contains("kategorisi pasif", CatalogRules.ServiceItemError(kategorisiPasif));

        var gecerli = new ServiceItem { Name = "VPN", IsActive = true, Category = new Category { Name = "Ağ", IsActive = true } };
        Assert.Null(CatalogRules.ServiceItemError(gecerli));
    }

    // ───── Dosya günlüğü ─────────────────────────────────────────────────

    [Fact]
    public void Gunluk_satirinda_izleme_kodu_ve_istisna_bulunur()
    {
        var klasor = Path.Combine(Path.GetTempPath(), "sd-qa-birim-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            using (var provider = new FileLoggerProvider(klasor, LogLevel.Information, retainDays: 0))
            using (var activity = new Activity("qa-test").SetIdFormat(ActivityIdFormat.W3C).Start())
            {
                var log = provider.CreateLogger("QaKategori");
                log.LogDebug("Bu satır yazılmamalı (seviye altı)");
                log.LogError(new InvalidOperationException("ornek-hata"), "Kayıt {No}", 42);

                var metin = File.ReadAllText(provider.CurrentFile);
                Assert.Contains("[ERR] QaKategori", metin);
                Assert.Contains($"trace={activity.Id}", metin);
                Assert.Contains("Kayıt 42", metin);
                Assert.Contains("InvalidOperationException: ornek-hata", metin);
                Assert.DoesNotContain("yazılmamalı", metin);
            }
        }
        finally
        {
            try { Directory.Delete(klasor, true); } catch (IOException) { }
        }
    }
}
