using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.Tests.Integration;

// HATA SAYFASINDAKİ TAKİP NUMARASI ↔ GÜNLÜK DOSYASI
//
// Kullanıcı hata ekranında "Takip numarası: 00-…" görür ve destek ekibine
// iletir. Bu numara Logs/servicedesk-YYYYMMDD.log dosyasında aranınca
// hatanın TAM kaydı (istisna türü + yığın izi) bulunmalı. Bu test, bilerek
// hata fırlatan bir test uç noktasıyla uçtan uca doğrular.

// Yalnızca bu testte uygulamaya eklenen uç nokta
[Route("__test/hata")]
public class HataFirlatanController : Controller
{
    public const string Mesaj = "QA-ISTENEN-HATA";

    [HttpGet]
    public IActionResult Get() => throw new InvalidOperationException(Mesaj);
}

public class GunlukDosyaliFactory : ServiceDeskFactory
{
    public string GunlukKlasoru { get; } =
        Path.Combine(Path.GetTempPath(), "sd-qa-log-" + Guid.NewGuid().ToString("N")[..8]);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("FileLogging:Enabled", "true");
        builder.UseSetting("FileLogging:Path", GunlukKlasoru);
        builder.UseSetting("FileLogging:RetainDays", "0");

        builder.ConfigureTestServices(s =>
            s.AddControllersWithViews().AddApplicationPart(typeof(HataFirlatanController).Assembly));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { if (disposing && Directory.Exists(GunlukKlasoru)) Directory.Delete(GunlukKlasoru, true); }
        catch (IOException) { }
    }
}

public class HataIzlemeKoduTests : IClassFixture<GunlukDosyaliFactory>
{
    private readonly GunlukDosyaliFactory _f;

    public HataIzlemeKoduTests(GunlukDosyaliFactory factory) => _f = factory;

    private static readonly Regex TakipNo = new(@"Takip numarası:\s*<code>([^<]+)</code>");

    private string GunlukMetni()
    {
        var dosyalar = Directory.Exists(_f.GunlukKlasoru)
            ? Directory.GetFiles(_f.GunlukKlasoru, "servicedesk-*.log")
            : Array.Empty<string>();
        Assert.NotEmpty(dosyalar);

        return string.Concat(dosyalar.Select(d =>
        {
            using var fs = new FileStream(d, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs);
            return sr.ReadToEnd();
        }));
    }

    [Fact]
    public async Task Hata_sayfasindaki_takip_numarasi_gunluk_dosyasinda_istisnayla_birlikte_bulunur()
    {
        using var b = TestBrowser.Anonymous(_f);
        var r = await b.Client.GetAsync("/__test/hata");

        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        // Kullanıcı teknik ayrıntı görmez
        Assert.DoesNotContain(HataFirlatanController.Mesaj, html);
        Assert.DoesNotContain("InvalidOperationException", html);

        var eslesme = TakipNo.Match(html);
        Assert.True(eslesme.Success, "Hata sayfasında takip numarası yok");
        var no = eslesme.Groups[1].Value.Trim();

        // Günlük dosyası: aynı numara + istisnanın kendisi
        var gunluk = GunlukMetni();
        Assert.Contains(no, gunluk);

        // Numaranın geçtiği kayıtlardan biri istisnanın kendisi ([ERR] + mesaj + yığın izi)
        var kayitlar = Regex.Split(gunluk, @"(?m)^(?=\d{4}-\d{2}-\d{2} )")
            .Where(k => k.Contains(no, StringComparison.Ordinal)).ToList();
        Assert.Contains(kayitlar, k => k.Contains("[ERR]") && k.Contains(HataFirlatanController.Mesaj)
                                       && k.Contains("InvalidOperationException"));
    }

    [Fact]
    public async Task Her_hata_farkli_takip_numarasi_alir()
    {
        using var b = TestBrowser.Anonymous(_f);
        var a = TakipNo.Match(WebUtility.HtmlDecode(await (await b.Client.GetAsync("/__test/hata")).Content.ReadAsStringAsync()));
        var c = TakipNo.Match(WebUtility.HtmlDecode(await (await b.Client.GetAsync("/__test/hata")).Content.ReadAsStringAsync()));
        Assert.True(a.Success && c.Success);
        Assert.NotEqual(a.Groups[1].Value, c.Groups[1].Value);
    }
}
