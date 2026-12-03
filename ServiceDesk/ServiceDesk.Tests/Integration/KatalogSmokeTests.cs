using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// HİZMET KATALOĞU SMOKE TESTLERİ (haftalık görev listesi)
//
//   ✓ Portal formunda hizmet kalemi seçilince kategori / öncelik / tür'ün
//     otomatik dolması (applyServiceItem) için gereken veriler sayfada
//   ✓ Aynı kural sunucuda da uygulanır (JavaScript kapalı / elle POST)
//   ✓ Pasif kalem: sunucu reddeder ve NEDENİNİ açıkça söyler
//   ✓ Silinmiş / olmayan kalem: sunucu reddeder ve ne yapılacağını söyler
public class KatalogSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public KatalogSmokeTests(ServiceDeskFactory factory) => _f = factory;

    // Yönetici ekranından hizmet kalemi açar (AdminSmokeTests.Y04 ile aynı form)
    private async Task<int> HizmetAcAsync(TestBrowser admin, string ad, string kategoriId,
        string oncelik, string tur, string ekipId, bool aktif = true)
    {
        await admin.PostFormAsync("/Catalog/SaveServiceItem", "/Catalog",
            ("id", "0"), ("name", ad), ("code", $"QA-{QaOrtak.Ek()}"), ("description", "QA"),
            ("categoryId", kategoriId), ("defaultTeamId", ekipId),
            ("defaultPriority", oncelik), ("defaultType", tur), ("sortOrder", "90"),
            ("isActive", aktif ? "true" : "false"));
        return _f.Query(db => db.ServiceItems.AsNoTracking().Single(s => s.Name == ad).Id);
    }

    [Fact]
    public async Task Hizmet_secimi_icin_otomatik_doldurma_verisi_formda_bulunur()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Laptop arızası {QaOrtak.Ek()}";
        var id = await HizmetAcAsync(admin, ad, "2", "High", "Incident", "1");

        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var html = await user.GetHtmlAsync("/Portal/Create");

        // applyServiceItem() seçilen <option>'dan bu öznitelikleri okur
        var secenek = Regex.Match(html, $"<option[^>]*value=\"{id}\"[^>]*>");
        Assert.True(secenek.Success, "Hizmet kalemi formda listelenmedi");
        Assert.Contains("data-category-id=\"2\"", secenek.Value);
        Assert.Contains("data-default-priority=", secenek.Value);
        Assert.Contains("applyServiceItem", html);
    }

    [Fact]
    public async Task Hizmet_secilince_kategori_oncelik_ve_ekip_sunucuda_doldurulur()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"VPN erişimi {QaOrtak.Ek()}";
        var hizmetId = await HizmetAcAsync(admin, ad, "2", "High", "Incident", "1");

        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = $"Hizmetle talep {QaOrtak.Ek()}";

        // Kategori ve öncelik GÖNDERİLMİYOR (JavaScript kapalı tarayıcı)
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Hizmet kalemiyle açıldı"), ("ServiceItemId", hizmetId.ToString()));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var t = _f.Query(db => db.Tickets.AsNoTracking().Single(x => x.Title == baslik));
        Assert.Equal(hizmetId, t.ServiceItemId);
        Assert.Equal(2, t.CategoryId);
        Assert.Equal(Priority.High, t.Priority);
        Assert.Equal(1, t.AssignedTeamId);
    }

    [Fact]
    public async Task Pasif_hizmet_kalemi_ile_talep_acilmaz_ve_nedeni_soylenir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Eski yazıcı hizmeti {QaOrtak.Ek()}";
        var hizmetId = await HizmetAcAsync(admin, ad, "2", "Low", "Incident", "1");

        // Kullanıcı formu açtıktan sonra yönetici kalemi pasifleştirir
        QaOrtak.Isle(_f, db => db.ServiceItems.Single(s => s.Id == hizmetId).IsActive = false);

        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = $"Pasif hizmet {QaOrtak.Ek()}";
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Deneme"), ("ServiceItemId", hizmetId.ToString()));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var html = QaOrtak.Cozulmus(r);
        Assert.Contains("artık kullanılmıyor (pasif)", html);
        Assert.Contains(ad, html);
        Assert.Empty(_f.Query(db => db.Tickets.AsNoTracking().Where(t => t.Title == baslik).ToList()));

        // Pasif kalem formda listelenmez
        Assert.DoesNotContain(ad, await user.GetHtmlAsync("/Portal/Create"));
    }

    [Fact]
    public async Task Olmayan_hizmet_kalemi_ile_talep_acilmaz_ve_ne_yapilacagi_soylenir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = $"Olmayan hizmet {QaOrtak.Ek()}";
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Deneme"), ("ServiceItemId", "987654"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Seçtiğiniz hizmet bulunamadı", QaOrtak.Cozulmus(r));
        Assert.Empty(_f.Query(db => db.Tickets.AsNoTracking().Where(t => t.Title == baslik).ToList()));
    }
}
