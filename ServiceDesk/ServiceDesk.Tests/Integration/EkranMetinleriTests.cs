using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// SDS-350 / SDS-302 / SDS-303 — EKRANDAKİ METİNLER
//
// Üç konuyu ekran üzerinden korur:
//   • Tarihler Türkiye saatiyle basılıyor (UTC değil)
//   • Doğrulama mesajları Türkçe ve her ekranda aynı cümle
//   • Boş liste metinleri üç durumu ayırıyor ve eyleme bağlanıyor
public class EkranMetinleriTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public EkranMetinleriTests(ServiceDeskFactory factory) => _f = factory;

    private static string Ek() => Guid.NewGuid().ToString("N")[..6];

    private void Isle(Action<AppDbContext> islem)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        islem(db);
        db.SaveChanges();
    }

    private async Task<int> TalepAcAsync(TestBrowser user, string baslik)
    {
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Metin senaryosu."),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", "2"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);
    }

    // ───── SDS-350: tarihler Türkiye saatiyle ────────────────────────────

    [Fact]
    public async Task T01_talep_detayinda_tarihler_turkiye_saatiyle_basilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var id = await TalepAcAsync(user, $"Saat kontrolu {Ek()}");

        // Bilinen bir UTC anı: 1 Aralık 2026 09:30 UTC → 12:30 (UTC+3)
        var acilisUtc = new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc);
        Isle(db =>
        {
            var t = db.Tickets.Single(x => x.Id == id);
            t.CreatedAt = acilisUtc;
            t.SlaDueAt = acilisUtc.AddHours(24);
        });

        var html = await admin.GetHtmlAsync($"/Tickets/Details/{id}");

        // Yerel saat yazılı, UTC saati YAZILI DEĞİL
        Assert.Contains("01.12.2026 12:30", html);
        Assert.DoesNotContain("01.12.2026 09:30", html);

        // Aynı an listede de aynı biçimde
        Assert.Contains("02.12.2026 12:30", html);   // SLA bitişi (+24 saat)
    }

    [Fact]
    public async Task T01b_yorum_ve_gecmis_zamanlari_da_yerel_saatle_basilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var id = await TalepAcAsync(user, $"Yorum saati {Ek()}");
        await admin.PostMultipartAsync($"/Tickets/AddComment/{id}", $"/Tickets/Details/{id}",
            new[] { ("body", "Zaman damgasi kontrolu.") });

        var yorumUtc = new DateTime(2026, 12, 1, 21, 15, 0, DateTimeKind.Utc);
        Isle(db =>
        {
            foreach (var c in db.TicketComments.Where(c => c.TicketId == id)) c.CreatedAt = yorumUtc;
            foreach (var h in db.TicketHistories.Where(h => h.TicketId == id)) h.ChangedAt = yorumUtc;
        });

        // 21:15 UTC → ertesi gün 00:15: hem saat hem GÜN değişmeli
        var html = await admin.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("02.12.2026 00:15", html);
        Assert.DoesNotContain("01.12.2026 21:15", html);
    }

    [Fact]
    public async Task T01c_denetim_kaydi_saniyeli_ve_yerel()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var anUtc = new DateTime(2026, 12, 1, 6, 5, 9, DateTimeKind.Utc);
        Isle(db => db.AuditLogs.Add(new AuditLog
        {
            Action = AuditAction.RateLimited,
            Detail = "Saat bicimi kontrolu " + Ek(),
            CreatedAt = anUtc
        }));

        var html = await admin.GetHtmlAsync("/Audit");
        Assert.Contains("01.12.2026 09:05:09", html);
    }

    // ───── SDS-302: doğrulama mesajları ──────────────────────────────────

    [Fact]
    public async Task D01_zorunlu_alan_mesajlari_turkce()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", ""), ("Description", ""), ("Type", "Incident"),
            ("Priority", "Medium"), ("CategoryId", ""));

        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        Assert.Contains("Başlık alanı zorunludur.", html);
        Assert.Contains("Açıklama alanı zorunludur.", html);
        // .NET'in İngilizce varsayılanı hiçbir yerde kalmadı
        Assert.DoesNotContain("field is required", html);
        Assert.DoesNotContain("The value '' is invalid", html);
    }

    // Aynı kural iki ayrı ekranda AYNI cümleyi vermeli (eskiden
    // "Ad girin" / "Adınızı girin" diye ikiye ayrılıyordu)
    [Fact]
    public async Task D02_ayni_kural_her_ekranda_ayni_mesaji_verir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        // (1) Kullanıcı ekleme ekranı
        var r = await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
            ("Id", "0"), ("FirstName", ""), ("LastName", ""), ("Email", ""),
            ("Role", "User"), ("DepartmentId", "1"));
        var kullaniciHtml = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        // (2) Profil ekranı (ProfileController.Update, Bind öneki "Profile")
        r = await admin.PostFormAsync("/Profile/Update", "/Profile",
            ("Profile.FirstName", ""), ("Profile.LastName", ""), ("Profile.PhoneNumber", "05321110001"));
        var profilHtml = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        foreach (var html in new[] { kullaniciHtml, profilHtml })
        {
            Assert.Contains(Dogrulama.Ad, html);
            Assert.Contains(Dogrulama.Soyad, html);
        }
    }

    // Mesaj NE YAPILACAĞINI söylemeli: biçim kuralında örnek olmalı
    [Fact]
    public async Task D03_bicim_mesajlari_ornek_icerir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var r = await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
            ("Id", "0"), ("FirstName", "Test"), ("LastName", "Kullanici"),
            ("Email", "gecersiz-adres"), ("Role", "User"), ("DepartmentId", "1"));

        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        Assert.Contains(Dogrulama.EpostaBicimi, html);
        Assert.Contains("ad@alan.com", html);
    }

    // İstemci ve sunucu AYNI metni kullanır: data-val-* öznitelikleri
    // sunucunun döndürdüğü cümlenin aynısını taşır
    [Fact]
    public async Task D04_istemci_ve_sunucu_mesaji_ayni()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var form = await admin.GetHtmlAsync("/Users/Edit");

        Assert.Contains($"data-val-required=\"{Dogrulama.Ad}\"", form);
        Assert.Contains($"data-val-required=\"{Dogrulama.Soyad}\"", form);
        Assert.Contains($"data-val-email=\"{Dogrulama.EpostaBicimi}\"", form);

        // Uzunluk metni attribute'un KENDİ sınırını yazar (sayı iki yerde durmaz)
        Assert.Contains("en fazla 50 karakter olabilir.", form);
    }

    // Zorunlu alan BOŞ gönderildiğinde model bağlama onu null'a çevirir;
    // controller doğrudan .Trim() çağırırsa kullanıcı doğrulama mesajı
    // yerine 500 hata sayfası görür. İki uçta da yaşanıyordu.
    [Theory]
    [InlineData("/Users/Edit")]
    [InlineData("/Users/Invite")]
    public async Task D05_bos_zorunlu_alan_hata_sayfasi_degil_mesaj_verir(string url)
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var r = await admin.PostFormAsync(url, url,
            ("Id", "0"), ("FirstName", ""), ("LastName", ""), ("Email", ""),
            ("Role", "User"), ("DepartmentId", "1"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains(Dogrulama.Eposta, html);
        Assert.DoesNotContain("Beklenmeyen bir hata oluştu", html);
    }

    // ───── SDS-303: boş liste durumları ──────────────────────────────────

    [Fact]
    public async Task B01_filtreye_uyan_kayit_yoksa_kayit_yok_denmez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        // Seed'de talep var; hiçbir şeye uymayan bir arama yapılıyor
        Assert.True(_f.Query(db => db.Tickets.AsNoTracking().Any()));

        var html = await admin.GetHtmlAsync("/Tickets?q=zzzyyyxxx-olmayan-kayit");

        Assert.Contains("Seçtiğiniz filtrelere uyan talep bulunamadı.", html);
        Assert.Contains("Filtreleri temizle", html);
        // Blok tablonun GÖVDESİNE doğru yerleşiyor (satır + tüm sütunlar)
        Assert.Contains("<td colspan=\"8\"", html);   // seçim kutusu + 7 sütun
        // "Hiç talep yok" metni bu durumda GÖSTERİLMEZ
        Assert.DoesNotContain("Henüz açılmış talep yok.", html);
    }

    [Fact]
    public async Task B02_hic_talebi_olmayan_kullanici_eyleme_yonlendirilir()
    {
        // OtherUser'ın seed'de bir talebi var; yeni bir hesapla bakmak yerine
        // o talebi geçici olarak başka kullanıcıya taşımak yerine, talebi
        // olmayan kullanıcıyı kullanıyoruz: Agent portalda kendi talebini görür
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        Assert.False(_f.Query(db => db.Tickets.AsNoTracking()
            .Any(t => t.RequesterId == _f.UserIdOf(ServiceDeskFactory.Agent))));

        var html = await agent.GetHtmlAsync("/Portal");

        Assert.Contains("Henüz talebiniz yok.", html);
        Assert.Contains("Yeni talep oluştur", html);
        Assert.DoesNotContain("Seçtiğiniz filtrelere uyan", html);
    }

    [Fact]
    public async Task B03_okunmamis_bildirim_suzgeci_filtre_metni_verir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        // Okunmamış bildirim yok: süzgeç açıkken FİLTRE metni gelmeli
        var html = await admin.GetHtmlAsync("/Notifications?unreadOnly=true");
        Assert.Contains("Okunmamış bildiriminiz yok.", html);
        Assert.Contains("Tüm bildirimleri gör", html);

        // Süzgeç kapalıyken "hiç bildirim yok" metni
        html = await admin.GetHtmlAsync("/Notifications");
        Assert.Contains("Henüz bildiriminiz yok.", html);
    }

    [Fact]
    public async Task B04_bilgi_bankasi_bos_ve_filtreli_durumu_ayirir()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        // Seed'de yayında makale var → filtreye uymayan arama "filtre" metni verir
        var html = await agent.GetHtmlAsync("/Knowledge?q=zzzyyyxxx-olmayan-makale");
        Assert.Contains("Seçtiğiniz filtrelere uyan makale bulunamadı.", html);
        Assert.Contains("Filtreleri temizle", html);
        Assert.DoesNotContain("Bilgi bankası henüz boş.", html);
    }

    [Fact]
    public async Task B05_arsiv_bosken_aktif_listeye_yonlendirir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync("/Tickets/Archived");

        Assert.Contains("Arşivde talep yok.", html);
        Assert.Contains("Aktif taleplere dön", html);

        // Arşivde arama yapılınca metin FİLTRE metnine döner
        html = await admin.GetHtmlAsync("/Tickets/Archived?q=zzzyyyxxx");
        Assert.Contains("Seçtiğiniz filtrelere uyan arşivlenmiş talep bulunamadı.", html);
    }

    [Fact]
    public async Task B06_anket_listesi_bosken_ne_yapilacagini_soyler()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync("/Surveys");

        Assert.Contains("Henüz değerlendirme yok.", html);
        Assert.Contains("Anket şablonlarını aç", html);
    }

    // ───── SDS-303: hata ekranları ───────────────────────────────────────

    [Theory]
    [InlineData("/Tickets/Details/999999", "Kayıt bulunamadı")]
    [InlineData("/olmayan-bir-sayfa", "Kayıt bulunamadı")]
    public async Task B07_hata_ekrani_turkce_ve_yonlendirici(string url, string beklenen)
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var res = await admin.Client.GetAsync(url);
        var html = WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Contains(beklenen, html);
        Assert.Contains("Yönetim paneline dön", html);

        // Teknik ayrıntı sızmaz
        foreach (var sizinti in new[] { "Exception", "StackTrace", "SQLite", "SELECT", "at ServiceDesk." })
            Assert.DoesNotContain(sizinti, html);
    }

    [Fact]
    public async Task B08_oturum_suresi_uyarisi_ne_olacagini_soyler()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync("/Dashboard");

        Assert.Contains("Oturumunuz kapanmak üzere", html);
        Assert.Contains("giriş ekranına dönersiniz", html);
        Assert.Contains("Oturumu sürdür", html);
        Assert.Contains("Kalan süre", html);
    }
}
