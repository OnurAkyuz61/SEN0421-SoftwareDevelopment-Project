using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// GÜVENLİK TARAMASI (OWASP Top 10 gözden geçirmesi — docs/qa/guvenlik-incelemesi.md)
//
//   • Güvenlik başlıkları: CSP (nonce), X-Content-Type-Options, X-Frame-Options,
//     Referrer-Policy, Permissions-Policy
//   • CSP'nin gerçekten işe yaraması için sayfalarda satır içi olay özniteliği
//     (onclick, onsubmit …) kalmamalı ve her satır içi <script> nonce taşımalı
//   • A03 XSS: dosya adından JavaScript'e kaçış (bulunan ve düzeltilen hata)
//   • A01 açık yönlendirme: returnUrl ile başka siteye gönderilemez
public class GuvenlikTaramasiTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public GuvenlikTaramasiTests(ServiceDeskFactory factory) => _f = factory;

    private static readonly Regex SatirIciOlay = new(@"\son[a-z]+\s*=\s*[""']", RegexOptions.IgnoreCase);
    private static readonly Regex SatirIciBetik = new(@"<script(?![^>]*\bsrc=)([^>]*)>", RegexOptions.IgnoreCase);
    private static readonly Regex Nonce = new(@"'nonce-([A-Za-z0-9+/=_-]+)'");

    // ───── Başlıklar ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("/")]
    [InlineData("/Account/Login")]
    [InlineData("/health")]
    public async Task Her_yanitta_guvenlik_basliklari_vardir(string url)
    {
        using var b = TestBrowser.Anonymous(_f);
        var r = await b.Client.GetAsync(url);

        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", r.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("camera=()", r.Headers.GetValues("Permissions-Policy").Single());

        var csp = r.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Matches(Nonce, csp);

        // Betik kaynağında güvensiz izinler YOK
        var scriptSrc = csp.Split(';').Select(p => p.Trim()).Single(p => p.StartsWith("script-src"));
        Assert.DoesNotContain("'unsafe-inline'", scriptSrc);
        Assert.DoesNotContain("'unsafe-eval'", scriptSrc);
    }

    [Fact]
    public async Task Nonce_her_istekte_farklidir_ve_sayfadaki_betiklerle_eslesir()
    {
        using var b = TestBrowser.Anonymous(_f);

        var r1 = await b.Client.GetAsync("/Account/Login");
        var r2 = await b.Client.GetAsync("/Account/Login");
        var n1 = Nonce.Match(r1.Headers.GetValues("Content-Security-Policy").Single()).Groups[1].Value;
        var n2 = Nonce.Match(r2.Headers.GetValues("Content-Security-Policy").Single()).Groups[1].Value;
        Assert.NotEqual(n1, n2);

        // Sayfadaki her satır içi <script> bu isteğin nonce'unu taşır
        var html = QaOrtak.Ham(r1);
        var betikler = SatirIciBetik.Matches(html).Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(betikler); // tema betiği (_ThemeHead) her sayfada var
        Assert.All(betikler, attr => Assert.Contains($"nonce=\"{n1}\"", WebUtility.HtmlDecode(attr)));
    }

    // Ek dosya yanıtı kendi, daha sıkı CSP'sini (sandbox) korur
    [Fact]
    public async Task Ek_dosya_yanitinda_sandbox_CSP_ezilmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = $"CSP ek testi {QaOrtak.Ek()}";
        await user.PostMultipartAsync("/Portal/Create", "/Portal/Create",
            new[] { ("Title", baslik), ("Description", "Ek dosya CSP denemesi"), ("CategoryId", "2") },
            ("files", "ekran.png", TestBrowser.PngBytes(), "image/png"));

        var ekId = _f.Query(db => db.Attachments.AsNoTracking()
            .Where(a => a.Ticket!.Title == baslik).Select(a => a.Id).Single());

        var r = await user.Client.GetAsync($"/Attachments/Get/{ekId}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("sandbox", r.Headers.GetValues("Content-Security-Policy").Single());
    }

    // ───── Satır içi olay özniteliği kalmadı ─────────────────────────────

    [Theory]
    [InlineData("Admin", "/Users")]
    [InlineData("Admin", "/Tickets")]
    [InlineData("Admin", "/Tickets/Archived")]
    [InlineData("Admin", "/Reports/ManagementReview")]
    [InlineData("Admin", "/Knowledge")]
    [InlineData("Agent", "/Dashboard")]
    [InlineData("User", "/Portal")]
    [InlineData("User", "/Portal/Create")]
    [InlineData("User", "/Profile")]
    public async Task Sayfalarda_satir_ici_olay_ozniteligi_ve_noncesiz_betik_yoktur(string rol, string url)
    {
        var hesap = rol switch
        {
            "Admin" => ServiceDeskFactory.Admin,
            "Agent" => ServiceDeskFactory.Agent,
            _ => ServiceDeskFactory.User
        };
        using var b = await TestBrowser.LoginAsync(_f, hesap);
        var r = await b.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        var html = QaOrtak.Ham(r);
        var olay = SatirIciOlay.Match(html);
        Assert.False(olay.Success, $"{url} sayfasında satır içi olay özniteliği var: …{(olay.Success ? html.Substring(Math.Max(0, olay.Index - 60), 120) : "")}…");

        Assert.All(SatirIciBetik.Matches(html).Select(m => m.Groups[1].Value),
            attr => Assert.Contains("nonce=\"", attr));
    }

    // ───── A03 XSS: dosya adı ────────────────────────────────────────────
    //
    // HATA (düzeltildi): silme düğmesi onclick="return confirm('&quot;@f.FileName&quot; …')"
    // idi. Tarayıcı öznitelik değerindeki &#x27; kodunu ' olarak çözüp
    // JavaScript'e verdiği için  a'+alert(document.domain)+'.png  adlı dosya, onu
    // silmeye çalışan personelin tarayıcısında kod çalıştırıyordu (Chromium'da
    // denendi; bkz. docs/qa/guvenlik-incelemesi.md, BUG-001).
    [Fact]
    public async Task Dosya_adindaki_tirnak_JavaScripte_kacamaz()
    {
        const string kotuAd = "a'+alert(document.domain)+'.png";
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = $"XSS dosya adi {QaOrtak.Ek()}";

        var r = await user.PostMultipartAsync("/Portal/Create", "/Portal/Create",
            new[] { ("Title", baslik), ("Description", "Dosya adı XSS denemesi"), ("CategoryId", "2") },
            ("files", kotuAd, TestBrowser.PngBytes(), "image/png"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var talepId = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);

        // Yönetici talep detayını açar: silme düğmesi bu sayfada
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var detay = await admin.Client.GetAsync($"/Tickets/Details/{talepId}");
        Assert.Equal(HttpStatusCode.OK, detay.StatusCode);
        var ham = QaOrtak.Ham(detay);

        Assert.DoesNotContain("onclick", ham, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("confirm('", ham);
        // Ad HTML'de kodlanmış durur; ham hâli hiçbir yerde yok
        Assert.DoesNotContain("a'+alert(", ham);
        // Onay metni artık veri özniteliğinde (ui-actions.js düz metin olarak gösterir)
        Assert.Contains("data-confirm=", ham);
    }

    [Fact]
    public async Task Talep_basligi_ve_yorumdaki_html_kodlanir()
    {
        const string betik = "<script>alert('xss')</script>";
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baslik = $"XSS baslik {QaOrtak.Ek()} {betik}";

        await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", $"Açıklama {betik}"), ("CategoryId", "2"));
        var id = _f.Query(db => db.Tickets.AsNoTracking().Where(t => t.Title == baslik).Select(t => t.Id).SingleOrDefault());
        Assert.NotEqual(0, id);

        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        foreach (var url in new[] { $"/Tickets/Details/{id}", "/Tickets", $"/Portal/Details/{id}" })
        {
            var istemci = url.StartsWith("/Portal") ? user : admin;
            var r = await istemci.Client.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.DoesNotContain(betik, QaOrtak.Ham(r));
        }
    }

    // ───── A01 açık yönlendirme ──────────────────────────────────────────

    public static IEnumerable<object[]> KotuAdresler() => new[]
    {
        new object[] { "https://evil.example/phish" },
        new object[] { "//evil.example" },
        new object[] { "/\\evil.example" },
        new object[] { "\\\\evil.example" },
        new object[] { "https:evil.example" },
        new object[] { "javascript:alert(1)" },
        new object[] { " //evil.example" },
    };

    [Theory]
    [MemberData(nameof(KotuAdresler))]
    public async Task Giris_returnUrl_ile_baska_siteye_gonderilmez(string adres)
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.Agent);
        using var b = TestBrowser.Anonymous(_f);

        // Giriş formu adresi gizli alana yazmaz
        var sayfa = await b.Client.GetAsync($"/Account/Login?returnUrl={Uri.EscapeDataString(adres)}");
        Assert.DoesNotContain("evil.example", QaOrtak.Ham(sayfa));

        // Form kurcalanıp adres elle gönderilse de sonuç kendi panelidir
        var r = await b.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", hesap.Email), ("Password", ServiceDeskFactory.Password), ("ReturnUrl", adres));
        Assert.Equal("/Account/OtpChannel", r.Location());
        r = await b.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));
        r = await b.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify",
            ("Code", _f.Sms.LastCodeFor(hesap.Phone)!));

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Dashboard", QaOrtak.Hedef(r));
    }

    [Theory]
    [MemberData(nameof(KotuAdresler))]
    public async Task Bildirim_okundu_returnUrl_ile_baska_siteye_gonderilmez(string adres)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var r = await user.PostFormAsync("/Notifications/MarkRead", ("returnUrl", adres));

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Notifications", QaOrtak.Hedef(r));
    }

    [Fact]
    public async Task Ic_adrese_donus_calismaya_devam_eder()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var r = await user.PostFormAsync("/Notifications/MarkRead", ("returnUrl", "/Portal?page=2"));
        Assert.Equal("/Portal?page=2", QaOrtak.Hedef(r));
    }

    // ───── CSRF: JSON uçları ─────────────────────────────────────────────
    // Antiforgery belirteci almayan JSON uçları (toplu atama, chatbot) CSRF'e
    // karşı içerik türüyle korunur: başka bir sitedeki form yalnızca
    // text/plain, form-urlencoded veya multipart gönderebilir; ön kontrolsüz
    // application/json gönderemez. Sunucu bu türleri 415 ile reddetmeli.
    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    public async Task JSON_ucu_siteler_arasi_form_turunu_kabul_etmez(string tur)
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        var govde = $"{{\"ticketIds\":[{_f.OtherUsersTicketId}],\"assigneeId\":{agentId}}}";

        var r = await agent.Client.PostAsync("/Tickets/BulkAssign",
            new StringContent(govde, System.Text.Encoding.UTF8, tur));

        Assert.True(r.StatusCode is HttpStatusCode.UnsupportedMediaType or HttpStatusCode.BadRequest,
            $"Beklenen 415/400, gelen {(int)r.StatusCode}");
        Assert.NotEqual(agentId, _f.Query(db => db.Tickets.AsNoTracking()
            .Single(t => t.Id == _f.OtherUsersTicketId).AssigneeId));
    }

    // ───── A01 IDOR: başkasının kaydı ────────────────────────────────────
    // (Kapsamlı yetki matrisi: AuthorizationMatrixTests. Burada en kritik
    // nesne düzeyi kontroller tek yerde, güvenlik incelemesi kanıtı olarak.)

    [Theory]
    [InlineData("/Portal/Details/{0}")]
    [InlineData("/Portal/DetailsPartial/{0}")]
    public async Task Kullanici_baskasinin_talebini_goremez(string kalip)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var r = await user.Client.GetAsync(string.Format(kalip, _f.OtherUsersTicketId));
        Assert.True(r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"{kalip}: başkasının talebi {(int)r.StatusCode} döndü");
        Assert.DoesNotContain("Diger kullanicinin yazici arizasi", QaOrtak.Cozulmus(r));
    }

    [Fact]
    public async Task Kullanici_baskasinin_talebine_yorum_yazamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var once = _f.Query(db => db.TicketComments.Count(c => c.TicketId == _f.OtherUsersTicketId));

        await user.PostFormAsync($"/Portal/AddComment/{_f.OtherUsersTicketId}",
            "/Portal", ("body", "IDOR denemesi"));

        // Yanıt ne olursa olsun (404 / yönlendirme) başkasının talebine yorum EKLENMEDİ
        Assert.Equal(once, _f.Query(db => db.TicketComments.Count(c => c.TicketId == _f.OtherUsersTicketId)));
    }
}
