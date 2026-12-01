using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// SDS-307 · KULLANICI DAVETİ (uçtan uca).
//
// Akış: yönetici davet oluşturur → e-posta bağlantısı üretilir (burada
// FakeEmailSender'dan okunur, Development'ta aynı içerik loga yazılıyor) →
// davetli bağlantıdan şifre + telefon belirleyip hesabını kurar.
//
// Burada kalıcılaştırılan kurallar:
//   • Token tek kullanımlıktır ve süresi doludur; her iki durumda da
//     kullanıcıya anlaşılır TÜRKÇE mesaj çıkar (teknik ayrıntı sızmaz).
//   • Aynı e-postaya ikinci davet, ilk bağlantıyı geçersiz kılar.
//   • Kayıtlı e-postaya davet gönderilemez.
//   • Şifre karmaşıklık kuralı (PasswordRules) davet ekranında da işler.
//   • Hesap kurulduktan sonra kullanıcı rolüne göre doğru alana girer.
//   • Token veritabanında AÇIK DEĞİL, SHA-256 özeti olarak durur.
public class UserInviteFlowTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public UserInviteFlowTests(ServiceDeskFactory factory) => _f = factory;

    private const string GuclüSifre = "Davet#Sifre2026";

    // ───── yardımcılar ───────────────────────────────────────────────────

    // Yönetici davet oluşturur; e-postadaki bağlantıyı döner
    private async Task<(string Link, string Token)> DavetEtAsync(
        string email, UserRole rol = UserRole.User, string ad = "Davetli", string soyad = "Kişi")
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var res = await admin.PostFormAsync("/Users/Invite", "/Users/Invite",
            ("FirstName", ad), ("LastName", soyad), ("Email", email), ("Role", rol.ToString()));

        Assert.Equal("/Users", res.Location());

        var link = _f.Email.LinkTo(email);
        Assert.False(string.IsNullOrEmpty(link), $"{email} adresine davet e-postası gitmedi.");
        var token = _f.Email.TokenTo(email);
        Assert.False(string.IsNullOrEmpty(token), "Davet e-postasında token bulunamadı.");

        return (link!, token!);
    }

    // Davetli bağlantıdan hesabını kurar.
    // antiforgeryPage: ölü token denemelerinde davet sayfası açılmadığı için
    // belirteç giriş ekranından alınır (tarayıcıda da aynı: form çerezle çalışır).
    private async Task<HttpResponseMessage> HesapKurAsync(
        string link, string telefon, string sifre = GuclüSifre, string? sifreTekrar = null,
        string? antiforgeryPage = null)
    {
        using var davetli = TestBrowser.Anonymous(_f);
        return await davetli.PostFormAsync("/Account/AcceptInvite", antiforgeryPage ?? link,
            ("Token", TokenOf(link)),
            ("PhoneNumber", telefon),
            ("Password", sifre),
            ("ConfirmPassword", sifreTekrar ?? sifre));
    }

    private static string TokenOf(string link) =>
        WebUtility.UrlDecode(link[(link.IndexOf("token=", StringComparison.Ordinal) + 6)..]);

    private static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    // Yönlendirme sonrası giriş ekranındaki Türkçe uyarı metni
    private async Task<string> GirisEkraniMesajiAsync(TestBrowser browser) =>
        await browser.GetHtmlAsync("/Account/Login");

    // ───── mutlu yol ─────────────────────────────────────────────────────

    [Theory]
    [InlineData(UserRole.User, "05329001001", "/Portal")]
    [InlineData(UserRole.Agent, "05329001002", "/Dashboard")]
    [InlineData(UserRole.Admin, "05329001003", "/Dashboard")]
    public async Task Davetli_hesabini_kurar_ve_rolune_gore_dogru_alana_girer(
        UserRole rol, string telefon, string beklenenAnaSayfa)
    {
        var email = $"davet-{rol}@ornek.local".ToLowerInvariant();
        var (link, _) = await DavetEtAsync(email, rol);

        // Bağlantı açılıyor ve davetin bilgileri ekranda
        using var davetli = TestBrowser.Anonymous(_f);
        var sayfa = await davetli.GetHtmlAsync(link);
        Assert.Contains(email, sayfa);
        Assert.Contains(Ui.RoleText(rol), sayfa);

        var kurulum = await HesapKurAsync(link, telefon);
        Assert.Equal("/Account/Login", kurulum.Location());

        var kullanici = _f.Query(db => db.Users.AsNoTracking().Single(u => u.Email == email));
        Assert.Equal(rol, kullanici.Role);
        Assert.True(kullanici.IsActive);
        Assert.Equal(telefon, kullanici.PhoneNumber);
        // Şifreyi kendisi seçti: ilk girişte yeniden değiştirmesi istenmez
        Assert.False(kullanici.MustChangePassword);

        // Yeni hesapla gerçek giriş: rolüne göre doğru ana sayfa
        using var yeni = await TestBrowser.LoginAsync(
            _f.CreateBrowserClient(), _f.Sms,
            new TestAccount(email, telefon, rol), GuclüSifre);
        Assert.Equal(beklenenAnaSayfa, (await yeni.Client.GetAsync("/")).Location());
    }

    [Fact]
    public async Task Davet_ve_kabul_denetim_kaydina_duser()
    {
        const string email = "denetim-davet@ornek.local";
        var (link, _) = await DavetEtAsync(email);
        await HesapKurAsync(link, "05329001010");

        var kayitlar = _f.Query(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.Detail != null && a.Detail.Contains(email))
            .Select(a => a.Action).ToList());

        Assert.Contains(AuditAction.UserInvited, kayitlar);
        Assert.Contains(AuditAction.UserInviteAccepted, kayitlar);
    }

    // ───── token güvenliği ───────────────────────────────────────────────

    [Fact]
    public async Task Token_veritabaninda_acik_degil_hashli_tutulur()
    {
        const string email = "hash-davet@ornek.local";
        var (_, token) = await DavetEtAsync(email);

        var invite = _f.Query(db => db.UserInvites.AsNoTracking().Single(i => i.Email == email));

        Assert.NotEqual(token, invite.TokenHash);
        Assert.Equal(Hash(token), invite.TokenHash);
        Assert.Equal(64, invite.TokenHash.Length);                       // SHA-256 hex
        Assert.Matches("^[0-9A-F]{64}$", invite.TokenHash);
        // Ham token hiçbir alanda saklanmıyor
        Assert.DoesNotContain(token, invite.Email + invite.FirstName + invite.LastName + invite.TokenHash);
    }

    [Fact]
    public async Task Token_tek_kullanimliktir()
    {
        const string email = "tek-kullanim@ornek.local";
        var (link, _) = await DavetEtAsync(email);

        Assert.Equal("/Account/Login", (await HesapKurAsync(link, "05329001020")).Location());

        // Aynı bağlantı ikinci kez: hesap kurma ekranı açılmaz
        using var tekrar = TestBrowser.Anonymous(_f);
        var res = await tekrar.Client.GetAsync(link);
        Assert.Equal(HttpStatusCode.Found, res.StatusCode);
        Assert.Equal("/Account/Login", res.Location());

        var mesaj = await GirisEkraniMesajiAsync(tekrar);
        Assert.Contains("Davet bağlantısı geçersiz veya süresi dolmuş", mesaj);
        Assert.DoesNotContain("Exception", mesaj);

        // İkinci kez POST da hesap açmaz
        var tekrarPost = await HesapKurAsync(link, "05329001021", antiforgeryPage: "/Account/Login");
        Assert.Equal("/Account/Login", tekrarPost.Location());
        Assert.Equal(1, _f.Query(db => db.Users.Count(u => u.Email == email)));
    }

    [Fact]
    public async Task Suresi_dolmus_token_anlasilir_turkce_hata_verir()
    {
        const string email = "sure-dolmus@ornek.local";
        var (link, token) = await DavetEtAsync(email);

        // Davet süresi en az 1 saat (Auth:InviteHours); süreyi geçmişe çekiyoruz
        _f.Query(db =>
        {
            var invite = db.UserInvites.Single(i => i.TokenHash == Hash(token));
            invite.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            return db.SaveChanges();
        });

        using var davetli = TestBrowser.Anonymous(_f);
        var res = await davetli.Client.GetAsync(link);
        Assert.Equal("/Account/Login", res.Location());

        var mesaj = await GirisEkraniMesajiAsync(davetli);
        Assert.Contains("Davet bağlantısı geçersiz veya süresi dolmuş", mesaj);
        Assert.Contains("Yöneticinizden yeni davet isteyin", mesaj);
        // Teknik ayrıntı (token, sorgu, yığın izi) kullanıcıya gösterilmez
        Assert.DoesNotContain(token, mesaj);

        // Süresi dolmuş token ile POST da hesap açmaz
        var post = await HesapKurAsync(link, "05329001030", antiforgeryPage: "/Account/Login");
        Assert.Equal("/Account/Login", post.Location());
        Assert.Equal(0, _f.Query(db => db.Users.Count(u => u.Email == email)));
    }

    [Fact]
    public async Task Uydurma_token_hesap_acmaz()
    {
        using var davetli = TestBrowser.Anonymous(_f);
        var res = await davetli.Client.GetAsync("/Account/AcceptInvite?token=olmayan-bir-token");

        Assert.Equal("/Account/Login", res.Location());
        Assert.Contains("Davet bağlantısı geçersiz veya süresi dolmuş",
            await GirisEkraniMesajiAsync(davetli));
    }

    // ───── ikinci davet / kayıtlı kullanıcı ──────────────────────────────

    [Fact]
    public async Task Ikinci_davet_ilk_baglantiyi_gecersiz_kilar()
    {
        const string email = "ikinci-davet@ornek.local";

        var (ilkLink, ilkToken) = await DavetEtAsync(email, UserRole.User, "Ilk", "Davet");
        var (ikinciLink, ikinciToken) = await DavetEtAsync(email, UserRole.Agent, "Ikinci", "Davet");

        Assert.NotEqual(ilkToken, ikinciToken);

        // İlk bağlantı artık çalışmaz
        using var eski = TestBrowser.Anonymous(_f);
        Assert.Equal("/Account/Login", (await eski.Client.GetAsync(ilkLink)).Location());
        Assert.Contains("Davet bağlantısı geçersiz veya süresi dolmuş",
            await GirisEkraniMesajiAsync(eski));

        // Yalnızca son davet açık; eskisi kullanılmış işaretlenmiş
        Assert.Equal(1, _f.Query(db => db.UserInvites.Count(i => i.Email == email && i.UsedAt == null)));

        // İkinci bağlantı çalışır ve son davetin rolü geçerlidir
        Assert.Equal("/Account/Login", (await HesapKurAsync(ikinciLink, "05329001040")).Location());
        Assert.Equal(UserRole.Agent,
            _f.Query(db => db.Users.AsNoTracking().Single(u => u.Email == email).Role));
    }

    [Fact]
    public async Task Kayitli_kullaniciya_davet_gonderilemez()
    {
        var email = ServiceDeskFactory.Agent.Email;
        var oncekiPosta = _f.Email.CountTo(email);

        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var res = await admin.PostFormAsync("/Users/Invite", "/Users/Invite",
            ("FirstName", "Zaten"), ("LastName", "Kayıtlı"), ("Email", email),
            ("Role", UserRole.User.ToString()));

        // Form yeniden gösterilir (yönlendirme yok) ve Türkçe hata açıklar
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var html = WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());
        Assert.Contains("Bu e-posta zaten kayıtlı", html);

        Assert.Equal(0, _f.Query(db => db.UserInvites.Count(i => i.Email == email)));
        Assert.Equal(oncekiPosta, _f.Email.CountTo(email));   // e-posta gitmedi
    }

    // Davet açıkken hesap başka yoldan (yönetici elle) kurulduysa bağlantı kapanır
    [Fact]
    public async Task Davet_acikken_hesap_olusursa_baglanti_kapanir()
    {
        const string email = "arada-olusan@ornek.local";
        var (link, _) = await DavetEtAsync(email);

        _f.Query(db =>
        {
            db.Users.Add(new AppUser
            {
                FirstName = "Arada", LastName = "Oluşan", Email = email,
                PhoneNumber = "05329001050", Role = UserRole.User, IsActive = true,
                CreatedAt = DateTime.UtcNow, PasswordHash = "x"
            });
            return db.SaveChanges();
        });

        using var davetli = TestBrowser.Anonymous(_f);
        var res = await davetli.Client.GetAsync(link);

        Assert.Equal("/Account/Login", res.Location());
        Assert.Contains("Bu e-posta ile zaten bir hesap var", await GirisEkraniMesajiAsync(davetli));
    }

    // ───── şifre ve telefon kuralları ────────────────────────────────────

    [Theory]
    [InlineData("kisa1!A", "en az 8 karakter")]           // uzunluk
    [InlineData("hepsikucuk1", "büyük harf")]             // karmaşıklık
    [InlineData("HEPSIBUYUK1", "büyük harf")]             // küçük harf + özel karakter yok
    [InlineData("Sifresiz#Abc", "büyük harf")]            // rakam yok
    public async Task Zayif_sifre_davet_ekraninda_reddedilir(string sifre, string beklenenParca)
    {
        var email = $"zayif-{sifre.Length}-{Math.Abs(sifre.GetHashCode()) % 1000}@ornek.local";
        var (link, _) = await DavetEtAsync(email);

        using var davetli = TestBrowser.Anonymous(_f);
        var res = await davetli.PostFormAsync("/Account/AcceptInvite", link,
            ("Token", TokenOf(link)), ("PhoneNumber", "05329001060"),
            ("Password", sifre), ("ConfirmPassword", sifre));

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);      // form hatayla geri gelir
        var html = WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());
        Assert.Contains(beklenenParca, html);

        Assert.Equal(0, _f.Query(db => db.Users.Count(u => u.Email == email)));
        // Başarısız denemede token tükenmez: kullanıcı yeniden deneyebilir
        Assert.Equal(1, _f.Query(db => db.UserInvites.Count(i => i.Email == email && i.UsedAt == null)));
    }

    [Fact]
    public async Task Sifre_tekrari_uyusmazsa_hesap_olusmaz()
    {
        const string email = "sifre-tekrar@ornek.local";
        var (link, _) = await DavetEtAsync(email);

        var res = await HesapKurAsync(link, "05329001070", GuclüSifre, "Baska#Sifre2026");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains(ServiceDesk.Models.Dogrulama.SifrelerAyniOlmali,
            WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));
        Assert.Equal(0, _f.Query(db => db.Users.Count(u => u.Email == email)));
    }

    [Fact]
    public async Task Baskasinin_telefonuyla_hesap_kurulamaz()
    {
        const string email = "telefon-cakisma@ornek.local";
        var (link, _) = await DavetEtAsync(email);

        var res = await HesapKurAsync(link, ServiceDeskFactory.Agent.Phone);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("başka bir hesapta kayıtlı",
            WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));
        Assert.Equal(0, _f.Query(db => db.Users.Count(u => u.Email == email)));
    }

    [Fact]
    public async Task Telefonsuz_hesap_kurulamaz()
    {
        const string email = "telefonsuz@ornek.local";
        var (link, _) = await DavetEtAsync(email);

        var res = await HesapKurAsync(link, "");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains(ServiceDesk.Models.Dogrulama.Telefon,
            WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync()));
        Assert.Equal(0, _f.Query(db => db.Users.Count(u => u.Email == email)));
    }

    // ───── yetki ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Davet_ekrani_yalnizca_yoneticiye_acik()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var anonim = TestBrowser.Anonymous(_f);

        Assert.Equal("/Portal", (await user.Client.GetAsync("/Users/Invite")).Location());
        Assert.Equal("/Dashboard", (await agent.Client.GetAsync("/Users/Invite")).Location());
        Assert.Equal("/Account/Login", (await anonim.Client.GetAsync("/Users/Invite")).Location());
    }

    [Fact]
    public async Task Oturum_acikken_davet_baglantisi_kendi_alanina_yonlendirir()
    {
        const string email = "oturum-acik@ornek.local";
        var (link, _) = await DavetEtAsync(email);

        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var res = await user.Client.GetAsync(link);

        Assert.Equal("/Portal", res.Location());
        // Davet tükenmedi: davetli kendi tarayıcısından kullanabilir
        Assert.Equal(1, _f.Query(db => db.UserInvites.Count(i => i.Email == email && i.UsedAt == null)));
    }
}
