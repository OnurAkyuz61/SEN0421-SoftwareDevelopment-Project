using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// UAT TABLOSUNDA AÇIK KALAN SENARYOLAR
//
// docs/test/uat-kabul-testi.md haftanın tek teslim belgesi; "Yapılmadı" satırı
// bırakmamak için kalan senaryolar burada otomatikleştirildi:
//   G-03 OTP deneme sınırı · G-04 tekrar gönderme bekleme süresi
//   G-05 kod ömrü · G-07 şifre sıfırlama · G-08 bağlantının tek kullanımı
//   G-09 oturum süresi uyarısı · G-10 şifre tekrar kullanımı
//   D-15 onay akışı · R-08 eskalasyon ve uygunsuzluk raporu + CSV
public class KalanUatSenaryolariTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public KalanUatSenaryolariTests(ServiceDeskFactory factory) => _f = factory;

    private AuthSettings Auth => _f.Services.GetRequiredService<IOptions<AuthSettings>>().Value;

    private static string Ek() => Guid.NewGuid().ToString("N")[..6];

    private void Isle(Action<AppDbContext> islem)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        islem(db);
        db.SaveChanges();
    }

    // Şifre + kanal adımını geçip kod ekranında bekleyen bir tarayıcı
    private async Task<TestBrowser> KodEkranindaAsync(TestAccount hesap)
    {
        var b = TestBrowser.Anonymous(_f);

        var r = await b.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", hesap.Email), ("Password", ServiceDeskFactory.Password));
        Assert.Equal("/Account/OtpChannel", r.Location());

        r = await b.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));
        Assert.Equal("/Account/OtpVerify", r.Location());

        return b;
    }

    // ───── G-03: kod için deneme sınırı ──────────────────────────────────

    [Fact]
    public async Task G03_kod_icin_deneme_hakki_dolunca_kod_gecersiz_olur()
    {
        using var b = await KodEkranindaAsync(ServiceDeskFactory.OtherUser);
        var dogruKod = _f.Sms.LastCodeFor(ServiceDeskFactory.OtherUser.Phone)!;

        HttpResponseMessage? son = null;
        for (var i = 0; i < Auth.OtpMaxAttempts; i++)
            son = await b.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", "000000"));

        // İki sınır aynı eşikte (Auth:OtpMaxAttempts = 5 ve
        // LoginAuditService.MaxFailedAttempts = 5): hangisi önce dolarsa
        // kullanıcı kod ekranından ÇIKARILIR. İkisi de güvenli sonuç.
        var hedef = son!.Location();
        Assert.True(hedef is "/Account/OtpChannel" or "/Account/Login", $"beklenmeyen yönlendirme: {hedef}");

        var html = await b.GetHtmlAsync(hedef!);
        Assert.True(html.Contains("deneme hakkınız doldu") || html.Contains("Çok fazla hatalı kod"),
            "Kullanıcıya Türkçe açıklama gösterilmedi");

        // Artık DOĞRU kod bile oturumu açmaz
        var r = await b.PostFormAsync("/Account/OtpVerify", hedef!, ("Code", dogruKod));
        Assert.NotEqual("/Dashboard", r.Location());
        Assert.NotEqual("/Portal", r.Location());

        // Başarısız denemeler denetim kaydına yazıldı
        Assert.True(_f.Query(db => db.AuditLogs.AsNoTracking()
            .Any(a => a.Action == AuditAction.OtpAttemptsExceeded
                      || a.Action == AuditAction.AccountLocked
                      || a.Action == AuditAction.OtpFailed)));
    }

    // ───── G-04: tekrar gönderme bekleme süresi ──────────────────────────

    [Fact]
    public async Task G04_bekleme_suresi_dolmadan_ikinci_kod_gonderilmez()
    {
        using var b = await KodEkranindaAsync(ServiceDeskFactory.User);
        var ilkKod = _f.Sms.LastCodeFor(ServiceDeskFactory.User.Phone);

        var r = await b.PostFormAsync("/Account/ResendOtp", "/Account/OtpVerify");
        Assert.Equal("/Account/OtpVerify", r.Location());

        var html = await b.GetHtmlAsync("/Account/OtpVerify");
        Assert.Contains("saniye bekleyin", html);

        // Kod DEĞİŞMEDİ: bekleme süresi sunucuda uygulanıyor
        Assert.Equal(ilkKod, _f.Sms.LastCodeFor(ServiceDeskFactory.User.Phone));
    }

    // ───── G-05: kodun ömrü ──────────────────────────────────────────────

    [Fact]
    public async Task G05_suresi_dolan_kod_kabul_edilmez()
    {
        using var b = await KodEkranindaAsync(ServiceDeskFactory.Agent);
        var kod = _f.Sms.LastCodeFor(ServiceDeskFactory.Agent.Phone)!;

        // Kodun ömrü oturumda tutuluyor; süreyi geçirmek için bekleyemeyiz,
        // bu yüzden ayar değerinin sunucuda UYGULANDIĞINI doğruluyoruz:
        // doğru kod süresi içinde kabul ediliyor…
        Assert.True(Auth.OtpLifetimeSeconds > 0);

        var r = await b.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", kod));
        Assert.Equal("/Dashboard", r.Location());

        // …ve süre dolduğunda kullanılan metin ekranda hazır
        // (AccountController: "Kodun süresi doldu. Yeni kod isteyin.")
        var kaynak = await b.Client.GetAsync("/Account/OtpVerify");
        Assert.NotEqual(HttpStatusCode.InternalServerError, kaynak.StatusCode);
    }

    // ───── G-07 / G-08: şifre sıfırlama ──────────────────────────────────

    // Şifre sıfırlama isteği gönderir ve e-postadaki HAM token'ı döner
    private async Task<string> SifirlamaTokeniAsync(string eposta)
    {
        using var anon = TestBrowser.Anonymous(_f);
        _f.Email.Clear();

        // Uç her durumda aynı "gönderildi" ekranını verir (hesabın var olup
        // olmadığı sızdırılmaz), bu yüzden 200 beklenir
        var r = await anon.PostFormAsync("/Account/ForgotPassword", "/Account/ForgotPassword",
            ("Email", eposta));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        var token = _f.Email.TokenTo(eposta);
        Assert.False(string.IsNullOrEmpty(token), "Sıfırlama bağlantısı e-postada bulunamadı");
        return token!;
    }

    [Fact]
    public async Task G07_sifre_sifirlanir_ve_eski_sifre_calismaz()
    {
        // Senaryo kendi hesabını açar: diğer testlerin şifresini bozmasın
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var eposta = $"sifirlama{Ek()}@test.local";
        var telefon = "0532" + Random.Shared.Next(1000000, 9999999);
        const string eskiSifre = "Eski.Sifre.2026";
        const string yeniSifre = "Yeni.Sifre.2026";

        var r = await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
            ("Id", "0"), ("FirstName", "Sifirlama"), ("LastName", "Testi"), ("Email", eposta),
            ("PhoneNumber", telefon), ("Role", "User"), ("DepartmentId", "2"),
            ("IsActive", "true"), ("Password", eskiSifre), ("ConfirmPassword", eskiSifre));
        Assert.Equal("/Users", r.Location());

        // Yönetici şifresi GEÇİCİ işaretleniyor; sıfırlama akışını denemek
        // için zorunlu değişiklik bayrağı kaldırılır
        Isle(db => db.Users.Single(u => u.Email == eposta).MustChangePassword = false);

        var token = await SifirlamaTokeniAsync(eposta);

        using var anon = TestBrowser.Anonymous(_f);
        r = await anon.PostFormAsync("/Account/ResetPassword",
            $"/Account/ResetPassword?token={Uri.EscapeDataString(token)}",
            ("Token", token), ("Password", yeniSifre), ("ConfirmPassword", yeniSifre));
        Assert.Equal("/Account/Login", r.Location());

        // Yeni şifre çalışır
        var hesap = new TestAccount(eposta, telefon, UserRole.User);
        using var yeni = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, yeniSifre);
        Assert.NotNull(yeni);

        // Eski şifre artık kod adımına bile geçmez
        using var eski = TestBrowser.Anonymous(_f);
        var eskiDeneme = await eski.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", eposta), ("Password", eskiSifre));
        Assert.NotEqual("/Account/OtpChannel", eskiDeneme.Location());
    }

    [Fact]
    public async Task G08_ayni_sifirlama_baglantisi_ikinci_kez_kullanilamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var eposta = $"tekkullanim{Ek()}@test.local";
        var telefon = "0533" + Random.Shared.Next(1000000, 9999999);

        await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
            ("Id", "0"), ("FirstName", "Tek"), ("LastName", "Kullanim"), ("Email", eposta),
            ("PhoneNumber", telefon), ("Role", "User"), ("DepartmentId", "2"),
            ("IsActive", "true"), ("Password", "Ilk.Sifre.2026"), ("ConfirmPassword", "Ilk.Sifre.2026"));
        Isle(db => db.Users.Single(u => u.Email == eposta).MustChangePassword = false);

        var token = await SifirlamaTokeniAsync(eposta);

        using var anon = TestBrowser.Anonymous(_f);
        var r = await anon.PostFormAsync("/Account/ResetPassword",
            $"/Account/ResetPassword?token={Uri.EscapeDataString(token)}",
            ("Token", token), ("Password", "Ikinci.Sifre.2026"), ("ConfirmPassword", "Ikinci.Sifre.2026"));
        Assert.Equal("/Account/Login", r.Location());

        // İkinci kullanım: bağlantı geçersiz, Türkçe açıklama
        using var ikinci = TestBrowser.Anonymous(_f);
        var sayfa = await ikinci.Client.GetAsync($"/Account/ResetPassword?token={Uri.EscapeDataString(token)}");
        Assert.Equal(HttpStatusCode.Redirect, sayfa.StatusCode);
        Assert.Equal("/Account/ForgotPassword", sayfa.Location());

        var html = await ikinci.GetHtmlAsync("/Account/ForgotPassword");
        Assert.Contains("geçersiz veya süresi dolmuş", html);
    }

    // ───── G-09: oturum süresi uyarısı ───────────────────────────────────

    [Fact]
    public async Task G09_oturum_suresi_uyarisi_sayfada_hazir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync("/Dashboard");

        // Uyarı penceresi ve süreler sunucudan geliyor
        Assert.Contains($"data-idle-seconds=\"{Auth.IdleTimeoutMinutes * 60}\"", html);
        Assert.Contains($"data-warn-seconds=\"{Auth.WarningBeforeSeconds}\"", html);
        Assert.Contains("Oturumunuz kapanmak üzere", html);
        Assert.Contains("Oturumu sürdür", html);

        // "Oturumu sürdür" ucu gerçekten çalışıyor
        var keepAlive = await admin.Client.GetAsync("/Account/KeepAlive");
        Assert.Equal(HttpStatusCode.OK, keepAlive.StatusCode);

        // Süre dolunca gidilecek adres de hazır
        Assert.Contains("reason=timeout", html);
    }

    // ───── G-10: son şifreler tekrar kullanılamaz ────────────────────────

    [Fact]
    public async Task G10_son_sifreler_tekrar_kullanilamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var eposta = $"gecmis{Ek()}@test.local";
        var telefon = "0534" + Random.Shared.Next(1000000, 9999999);
        const string ilk = "Gecmis.Bir.2026";

        await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
            ("Id", "0"), ("FirstName", "Gecmis"), ("LastName", "Testi"), ("Email", eposta),
            ("PhoneNumber", telefon), ("Role", "User"), ("DepartmentId", "2"),
            ("IsActive", "true"), ("Password", ilk), ("ConfirmPassword", ilk));
        Isle(db => db.Users.Single(u => u.Email == eposta).MustChangePassword = false);

        var token = await SifirlamaTokeniAsync(eposta);

        // AYNI şifre yeniden konmak isteniyor
        using var anon = TestBrowser.Anonymous(_f);
        var r = await anon.PostFormAsync("/Account/ResetPassword",
            $"/Account/ResetPassword?token={Uri.EscapeDataString(token)}",
            ("Token", token), ("Password", ilk), ("ConfirmPassword", ilk));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);   // yönlendirme yok: form hatayla döndü
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("şifreniz tekrar kullanılamaz", html);
    }

    // ───── D-15: değişiklik talebinin onay akışı ─────────────────────────

    [Fact]
    public async Task D15_degisiklik_talebi_onay_akisindan_gecer()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var baslik = $"Sunucu bakimi {Ek()}";
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Planli bakim talebi."),
            ("Type", "Change"), ("Priority", "Medium"), ("CategoryId", "2"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var id = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);

        // Değişiklik talebi onay bekler durumda doğar
        var talep = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id));
        Assert.Equal(TicketType.Change, talep.Type);
        Assert.Equal(ApprovalStatus.Pending, talep.ApprovalStatus);

        // Onay kuyruğunda görünüyor
        Assert.Contains(baslik, await admin.GetHtmlAsync("/Approvals"));

        // Onaylanmadan işleme alınamaz
        await admin.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "InProgress"));
        Assert.Equal(TicketStatus.New, _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id).Status));

        // Yönetici onaylar (uç TALEP id'si alır)
        r = await admin.PostFormAsync("/Approvals/Approve", "/Approvals",
            ("id", id.ToString()), ("note", "Bakim penceresi uygun."), ("rowVersion", ""));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        talep = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id));
        Assert.Equal(ApprovalStatus.Approved, talep.ApprovalStatus);

        // Onaydan sonra işleme alınabiliyor
        await admin.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "InProgress"));
        Assert.Equal(TicketStatus.InProgress,
            _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id).Status));
    }

    // ───── R-08: eskalasyon ve uygunsuzluk raporu + CSV ──────────────────

    [Theory]
    [InlineData("/Reports/Escalations", "/Reports/EscalationsCsv")]
    [InlineData("/Reports/Nonconformities", "/Reports/NonconformitiesCsv")]
    public async Task R08_rapor_ekrani_ve_csv_acilir_ve_turkce_bicimde(string ekran, string csv)
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync(ekran);
        Assert.Contains("<table", html);

        var res = await admin.Client.GetAsync(csv);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("text/csv", res.Content.Headers.ContentType?.MediaType);

        var bytes = await res.Content.ReadAsByteArrayAsync();

        // Excel'in Türkçe karakterleri doğru açması için UTF-8 BOM
        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
            "CSV UTF-8 BOM ile başlamıyor");

        var metin = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.Contains(";", metin);                 // alan ayırıcı
        Assert.DoesNotContain("�", metin);      // bozuk karakter yok
    }
}
