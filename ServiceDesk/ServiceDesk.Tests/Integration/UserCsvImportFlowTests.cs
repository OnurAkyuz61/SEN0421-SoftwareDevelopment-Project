using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// SDS-307 · CSV İLE TOPLU İÇE AKTARMA (uçtan uca).
//
// UserCsvImportTests ayrıştırma kurallarını birim düzeyinde tutuyor; burada
// ekranın kendisi test edilir: şablon indirme, dosya yükleme, sonuç ekranının
// kısmi başarıyı satır satır göstermesi, denetim kaydı ve yetki.
public class UserCsvImportFlowTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public UserCsvImportFlowTests(ServiceDeskFactory factory) => _f = factory;

    // Yükleme: BOM'suz UTF-8 (BOM'lu hâli ayrı testte)
    private async Task<string> AktarAsync(string csv, bool bom = false, string fileName = "kullanicilar.csv")
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var bytes = bom
            ? Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray()
            : Encoding.UTF8.GetBytes(csv);

        var res = await admin.PostMultipartAsync("/Users/ImportCsv", "/Users/ImportCsv",
            Array.Empty<(string, string)>(),
            ("file", fileName, bytes, "text/csv"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());
    }

    private AppUser? Kullanici(string email) =>
        _f.Query(db => db.Users.AsNoTracking().Include(u => u.Department).Include(u => u.Team)
            .FirstOrDefault(u => u.Email == email));

    // ───── şablon ────────────────────────────────────────────────────────

    [Fact]
    public async Task Sablon_bom_lu_utf8_olarak_iner_ve_kendi_kurallarindan_gecer()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var res = await admin.Client.GetAsync("/Users/ImportCsvTemplate");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("text/csv", res.Content.Headers.ContentType?.MediaType);
        Assert.Equal("kullanici-sablon.csv", res.Content.Headers.ContentDisposition?.FileNameStar
                                             ?? res.Content.Headers.ContentDisposition?.FileName);

        var bytes = await res.Content.ReadAsByteArrayAsync();
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes.Take(3).ToArray());   // Excel için BOM

        var metin = Encoding.UTF8.GetString(bytes);
        var parsed = UserCsvImport.Parse(metin);
        Assert.Empty(parsed.Errors);
        Assert.Single(parsed.Rows);
    }

    // ───── mutlu yol ─────────────────────────────────────────────────────

    [Fact]
    public async Task Gecerli_dosya_hesaplari_olusturur_ve_gecici_sifre_gosterir()
    {
        var csv = "Email;FirstName;LastName;Phone;Role;Department;Team;Password\n" +
                  "ia-ayse@ornek.local;Ayşe;Çelikkol;05329002001;Destek;Bilgi İşlem;Son Kullanıcı Desteği;\n" +
                  "ia-mehmet@ornek.local;Mehmet;Öztürk;05329002002;Yönetici;Muhasebe;;Kendi#Sifre2026\n";

        var html = await AktarAsync(csv);

        Assert.Contains("2 oluşturuldu", html);

        var ayse = Kullanici("ia-ayse@ornek.local")!;
        Assert.Equal(UserRole.Agent, ayse.Role);
        Assert.Equal("Ayşe", ayse.FirstName);
        Assert.Equal("Çelikkol", ayse.LastName);
        Assert.Equal("Bilgi İşlem", ayse.Department!.Name);
        Assert.Equal("Son Kullanıcı Desteği", ayse.Team!.Name);
        Assert.True(ayse.MustChangePassword);           // üretilen geçici şifre
        Assert.True(ayse.IsActive);

        var mehmet = Kullanici("ia-mehmet@ornek.local")!;
        Assert.Equal(UserRole.Admin, mehmet.Role);
        Assert.Equal("Muhasebe", mehmet.Department!.Name);
        Assert.True(mehmet.MustChangePassword);         // yönetici belirledi: ilk girişte değişir

        // Geçici şifre YALNIZCA bu ekranda; CSV'de şifre verilen satırda gösterilmez
        Assert.Contains("Geçici şifreler yalnızca bu sayfada gösterilir", html);
        Assert.Contains("(CSV'deki şifre kullanıldı)", html);
    }

    [Fact]
    public async Task Bom_lu_ve_bom_suz_utf8_ayni_sonucu_verir()
    {
        var bomsuz = "Email;FirstName;LastName\nbomsuz@ornek.local;Gülşah;Ünlüöz\n";
        var bomlu = "Email;FirstName;LastName\nbomlu@ornek.local;Gülşah;Ünlüöz\n";

        Assert.Contains("1 oluşturuldu", await AktarAsync(bomsuz));
        Assert.Contains("1 oluşturuldu", await AktarAsync(bomlu, bom: true));

        // Başlık BOM yüzünden tanınmazsa ilk sütun "Email" sayılmaz ve satır düşer
        Assert.Equal("Gülşah", Kullanici("bomsuz@ornek.local")!.FirstName);
        Assert.Equal("Gülşah", Kullanici("bomlu@ornek.local")!.FirstName);
        Assert.Equal("Ünlüöz", Kullanici("bomlu@ornek.local")!.LastName);
    }

    [Fact]
    public async Task Virgulle_ayrilmis_dosya_da_aktarilir()
    {
        var csv = "Email,FirstName,LastName,Role\n" +
                  "virgul@ornek.local,Deniz,Şahin,Destek\n";

        var html = await AktarAsync(csv);

        Assert.Contains("1 oluşturuldu", html);
        Assert.Equal(UserRole.Agent, Kullanici("virgul@ornek.local")!.Role);
    }

    // ───── kısmi başarı ve satır satır rapor ─────────────────────────────

    [Fact]
    public async Task Kismi_basari_satir_satir_raporlanir()
    {
        var csv = "Email;FirstName;LastName;Role\n" +
                  "kismi-iyi@ornek.local;Ali;Yılmaz;Destek\n" +    // 2 · oluşur
                  "gecersizposta;Veli;Demir;\n" +                  // 3 · e-posta
                  "\n" +                                           // 4 · boş satır
                  "kismi-rol@ornek.local;Ayşe;Kaya;SuperUser\n" +  // 5 · rol
                  "kismi-birim@ornek.local;Can;Ak;;\n" +           // 6 · oluşur
                  ServiceDeskFactory.Agent.Email + ";Test;Destek;\n"; // 7 · zaten kayıtlı

        var html = await AktarAsync(csv);

        Assert.Contains("2 oluşturuldu", html);
        Assert.Contains("1 mevcut e-posta atlandı", html);

        // Hata satırları DOSYADAKİ gerçek numarayla raporlanır (boş satır kaydırmaz)
        Assert.Contains("Satır 3", html);
        Assert.Contains("Geçersiz e-posta.", html);
        Assert.Contains("Satır 5", html);
        Assert.Contains("Rol geçersiz", html);

        // Atlanan satır da listelenir: yönetici kimin aktarılmadığını görür
        Assert.Contains("Satır 7", html);
        Assert.Contains(ServiceDeskFactory.Agent.Email, html);

        Assert.NotNull(Kullanici("kismi-iyi@ornek.local"));
        Assert.NotNull(Kullanici("kismi-birim@ornek.local"));
        Assert.Null(Kullanici("kismi-rol@ornek.local"));
    }

    [Fact]
    public async Task Var_olan_kullanici_atlanir_ve_degistirilmez()
    {
        var once = Kullanici(ServiceDeskFactory.User.Email)!;

        var csv = "Email;FirstName;LastName;Role\n" +
                  ServiceDeskFactory.User.Email + ";Degisti;Degisti;Yönetici\n";

        var html = await AktarAsync(csv);

        Assert.Contains("0 oluşturuldu", html);
        Assert.Contains("1 mevcut e-posta atlandı", html);

        var sonra = Kullanici(ServiceDeskFactory.User.Email)!;
        Assert.Equal(once.FirstName, sonra.FirstName);
        Assert.Equal(once.Role, sonra.Role);                      // rol yükseltilmedi
    }

    [Fact]
    public async Task Dosya_ici_yinelenen_eposta_tek_hesap_acar()
    {
        var csv = "Email;FirstName;LastName\n" +
                  "yineleme@ornek.local;Ali;Bir\n" +
                  "yineleme@ornek.local;Ali;Iki\n";

        var html = await AktarAsync(csv);

        Assert.Contains("1 oluşturuldu", html);
        Assert.Contains("birden fazla", html);
        Assert.Equal(1, _f.Query(db => db.Users.Count(u => u.Email == "yineleme@ornek.local")));
        Assert.Equal("Bir", Kullanici("yineleme@ornek.local")!.LastName);
    }

    [Fact]
    public async Task Eksik_kolon_dosyayi_reddeder_ve_hicbir_hesap_acilmaz()
    {
        var once = _f.Query(db => db.Users.Count());

        var html = await AktarAsync("Email;FirstName\neksik@ornek.local;Ali\n");

        Assert.Contains("Başlık satırında", html);
        Assert.Contains("0 oluşturuldu", html);
        Assert.Equal(once, _f.Query(db => db.Users.Count()));
    }

    [Fact]
    public async Task Bos_dosya_turkce_hata_verir()
    {
        var html = await AktarAsync("");

        Assert.Contains("CSV dosyası seçin", html);     // 0 bayt: model doğrulama
    }

    [Fact]
    public async Task Yalnizca_baslik_iceren_dosya_aktarilacak_satir_yok_der()
    {
        var html = await AktarAsync("Email;FirstName;LastName\n");

        Assert.Contains("Aktarılacak geçerli satır yok", html);
    }

    [Fact]
    public async Task Cok_buyuk_dosya_satir_siniriyla_reddedilir()
    {
        var sb = new StringBuilder("Email;FirstName;LastName\n");
        for (var i = 0; i < UserCsvImport.MaxRows + 5; i++)
            sb.Append($"buyuk{i}@ornek.local;Ad{i};Soyad{i}\n");

        var once = _f.Query(db => db.Users.Count());
        var html = await AktarAsync(sb.ToString());

        Assert.Contains($"En fazla {UserCsvImport.MaxRows} satır", html);
        Assert.Equal(once, _f.Query(db => db.Users.Count()));     // hepsi ya da hiçbiri
    }

    // Çok büyük dosya (3 MB, ~60.000 satır): kullanıcı yığın izi / zaman aşımı
    // değil anlaşılır Türkçe bir sınır mesajı görmeli ve hiçbir hesap açılmamalı.
    //
    // NOT: canlı sunucuda gövde 2 MB'ı aşınca istek controller'a hiç ulaşmaz
    // ([RequestSizeLimit]); TestServer bu özelliği (IHttpMaxRequestBodySizeFeature)
    // uygulamadığı için burada ikinci kapı, yani satır sınırı denetleniyor.
    [Fact]
    public async Task Cok_buyuk_dosya_anlasilir_sekilde_reddedilir()
    {
        var sb = new StringBuilder("Email;FirstName;LastName\n");
        while (sb.Length < 3 * 1024 * 1024)
            sb.Append($"cokbuyuk{sb.Length}@ornek.local;AdAdAdAdAd;SoyadSoyadSoyad\n");

        var once = _f.Query(db => db.Users.Count());
        var html = await AktarAsync(sb.ToString(), fileName: "cok-buyuk.csv");

        Assert.Contains($"En fazla {UserCsvImport.MaxRows} satır", html);
        Assert.DoesNotContain("Exception", html);
        Assert.DoesNotContain("StackTrace", html);
        Assert.Equal(once, _f.Query(db => db.Users.Count()));
    }

    [Fact]
    public async Task Csv_olmayan_dosya_reddedilir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var res = await admin.PostMultipartAsync("/Users/ImportCsv", "/Users/ImportCsv",
            Array.Empty<(string, string)>(),
            ("file", "kullanicilar.exe", new byte[] { 1, 2, 3 }, "application/octet-stream"));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("Yalnızca .csv dosyası yükleyin",
            WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Olmayan_birim_satiri_dusurur_hesabi_acmaz()
    {
        var csv = "Email;FirstName;LastName;Department\n" +
                  "olmayanbirim@ornek.local;Ali;Yılmaz;Uzay Dairesi\n";

        var html = await AktarAsync(csv);

        Assert.Contains("Birim bulunamadı", html);
        Assert.Null(Kullanici("olmayanbirim@ornek.local"));
    }

    [Fact]
    public async Task Zayif_sifreli_satir_dusurulur()
    {
        var csv = "Email;FirstName;LastName;Password\n" +
                  "zayifcsv@ornek.local;Ali;Yılmaz;kolay\n";

        var html = await AktarAsync(csv);

        Assert.Contains("Şifre", html);
        Assert.Null(Kullanici("zayifcsv@ornek.local"));
    }

    // ───── denetim kaydı ─────────────────────────────────────────────────

    [Fact]
    public async Task Ice_aktarma_denetim_kaydina_duser()
    {
        var csv = "Email;FirstName;LastName\ndenetimcsv@ornek.local;Ali;Yılmaz\n";

        await AktarAsync(csv);

        var kayit = _f.Query(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.Action == AuditAction.UsersCsvImported)
            .OrderByDescending(a => a.Id).FirstOrDefault());

        Assert.NotNull(kayit);
        Assert.Equal(ServiceDeskFactory.Admin.Email, kayit!.Email);
        Assert.Contains("CSV içe aktarma", kayit.Detail);
        Assert.Contains("oluşturuldu", kayit.Detail!);
    }

    // ───── yetki ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Ice_aktarma_yalnizca_yoneticiye_acik()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var anonim = TestBrowser.Anonymous(_f);

        foreach (var url in new[] { "/Users/ImportCsv", "/Users/ImportCsvTemplate" })
        {
            Assert.Equal("/Portal", (await user.Client.GetAsync(url)).Location());
            Assert.Equal("/Dashboard", (await agent.Client.GetAsync(url)).Location());
            Assert.Equal("/Account/Login", (await anonim.Client.GetAsync(url)).Location());
        }
    }

    [Fact]
    public async Task Destek_personeli_csv_ile_hesap_acamaz()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var res = await agent.PostMultipartAsync("/Users/ImportCsv", "/Dashboard",
            Array.Empty<(string, string)>(),
            ("file", "x.csv",
                Encoding.UTF8.GetBytes("Email;FirstName;LastName\nagentcsv@ornek.local;A;B\n"), "text/csv"));

        Assert.Equal("/Dashboard", res.Location());
        Assert.Null(Kullanici("agentcsv@ornek.local"));
    }
}
