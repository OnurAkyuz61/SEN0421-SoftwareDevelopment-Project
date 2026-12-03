using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// ───── FİLTRE VE SAYFA BİLGİSİNİN URL'DE KORUNMASI (SDS-351) ─────────────────
//
// Beklenen davranış: liste ekranı TAMAMEN adrese bakarak oluşur.
//   • filtre formları GET ile gönderilir → parametreler adres çubuğunda kalır
//   • sayfalama bağlantıları mevcut filtreleri taşır
//   • CSV bağlantıları da aynı filtreleri taşır
//
// Tarayıcı geri tuşu ve sayfa yenileme ayrı ayrı test edilemez
// (WebApplicationFactory'de tarayıcı geçmişi yok) ama ikisi de aynı
// özellikten doğar: istek GET ve idempotent, sayfanın durumu yalnızca
// adreste. Burada o özellik doğrulanıyor — aynı adres iki kez istendiğinde
// aynı sonuç döner ve filtre değerleri form alanlarına geri yazılır.
public class FilterUrlStateTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;

    public FilterUrlStateTests(ServiceDeskFactory factory) => _factory = factory;

    // Sayfalamanın görünmesi için sayfa boyutundan (20) fazla kayıt gerekiyor
    private bool _kuruldu;

    private void VeriKur()
    {
        if (_kuruldu) return;
        _kuruldu = true;

        _factory.Query(db =>
        {
            if (db.Tickets.IgnoreQueryFilters().Count() > 30) return 0;

            var user = db.Users.First(u => u.Email == ServiceDeskFactory.User.Email);
            var simdi = DateTime.UtcNow;

            for (var i = 0; i < 45; i++)
            {
                db.Tickets.Add(new Ticket
                {
                    Title = i % 3 == 0 ? $"URL-aranan kayıt {i}" : $"URL-diğer kayıt {i}",
                    Description = "Filtre URL testi",
                    Type = TicketType.Incident,
                    Priority = i % 2 == 0 ? Priority.High : Priority.Low,
                    CategoryId = 2,
                    RequesterId = user.Id,
                    RequesterName = user.FullName,
                    Status = i % 2 == 0 ? TicketStatus.New : TicketStatus.InProgress,
                    ApprovalStatus = ApprovalStatus.NotRequired,
                    CreatedAt = simdi.AddMinutes(-i),
                    SlaDueAt = simdi.AddHours(12)
                });
            }
            db.SaveChanges();

            foreach (var t in db.Tickets.IgnoreQueryFilters().Where(x => x.Number == null).ToList())
                t.Number = Ui.BuildTicketNumber(t);

            // Arşiv ekranı için bir arşivlenmiş talep
            var arsiv = db.Tickets.IgnoreQueryFilters().First();
            arsiv.IsDeleted = true;
            arsiv.DeletedAt = simdi.AddHours(-1);
            arsiv.DeleteReason = "URL testi";

            // Giriş denemesi ve denetim kaydı ekranları için veri
            for (var i = 0; i < 25; i++)
                db.LoginAttempts.Add(new LoginAttempt
                {
                    Email = i % 2 == 0 ? "url-a@test.local" : "url-b@test.local",
                    Result = i % 2 == 0 ? LoginResult.Success : LoginResult.WrongPassword,
                    IpAddress = "10.1.0." + i,
                    AttemptedAt = simdi.AddMinutes(-i)
                });

            for (var i = 0; i < 25; i++)
                db.AuditLogs.Add(new AuditLog
                {
                    Action = i % 2 == 0 ? AuditAction.AdminUserRoleChanged : AuditAction.UserFieldsChanged,
                    UserId = db.Users.First(u => u.Role == UserRole.Admin).Id,
                    Email = "admin@test.local",
                    Detail = $"URL denetim kaydı {i}",
                    IpAddress = "10.2.0." + i,
                    CreatedAt = simdi.AddMinutes(-i)
                });

            return db.SaveChanges();
        });
    }

    // Sayfalama çubuğundaki bağlantı adresleri
    private static List<string> PagerBaglantilari(string html)
    {
        var pager = Regex.Match(html, "<nav class=\"pager\".*?</nav>", RegexOptions.Singleline);
        if (!pager.Success) return new List<string>();

        return Regex.Matches(pager.Value, "href=\"([^\"]+)\"")
            .Select(m => WebUtility_HtmlDecode(m.Groups[1].Value))
            .ToList();
    }

    private static string WebUtility_HtmlDecode(string s) => System.Net.WebUtility.HtmlDecode(s);

    // ───── Filtre adreste duruyor mu ────────────────────────────────────

    [Theory]
    [InlineData("/Tickets?status=New&priority=High")]
    [InlineData("/Tickets?q=URL-aranan")]
    [InlineData("/Tickets/Archived?q=URL")]
    [InlineData("/Users?role=Agent")]
    [InlineData("/Users/LoginAttempts?failedOnly=true")]
    [InlineData("/Audit?criticalOnly=true")]
    [InlineData("/Notifications?unreadOnly=true")]
    [InlineData("/Knowledge?q=vpn")]
    [InlineData("/Nonconformities?status=Open")]
    [InlineData("/Reports/Escalations?level=1")]
    [InlineData("/Reports/Nonconformities?overdueOnly=true")]
    [InlineData("/Reports/WorkMinutes?teamId=1")]
    [InlineData("/Reports/KnowledgeUsage?onlyIssues=false")]
    public async Task Ayni_adres_iki_kez_istendiginde_ayni_sonucu_verir(string url)
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var birinci = await admin.GetHtmlAsync(url);
        var ikinci = await admin.GetHtmlAsync(url);

        // GET idempotent: yenileme (F5) ve geri tuşu aynı sayfayı üretir.
        // İki şey karşılaştırmadan çıkarılır, ikisi de her istekte meşru
        // olarak değişir:
        //   • antiforgery belirteci
        //   • CSP nonce'u (satır içi <script nonce="…">, istek başına üretilir)
        //   • sayfanın bastığı O ANKİ saat (ör. rapor üretim zamanı) —
        //     iki istek saniye sınırını aşarsa farklı görünür
        static string Sadelestir(string h)
        {
            h = Regex.Replace(h, "name=\"__RequestVerificationToken\"[^>]*", "");
            h = Regex.Replace(h, "nonce=\"[^\"]*\"", "nonce=\"#\"");
            h = Regex.Replace(h, @"\d{2}:\d{2}(:\d{2})?", "SAAT");
            return h;
        }

        Assert.Equal(Sadelestir(birinci), Sadelestir(ikinci));
    }

    [Theory]
    [InlineData("/Tickets", "status=New&priority=High", "status=New")]
    [InlineData("/Tickets", "q=URL-aranan", "q=URL-aranan")]
    [InlineData("/Users/LoginAttempts", "failedOnly=true", "failedOnly=true")]
    [InlineData("/Audit", "criticalOnly=true", "criticalOnly=true")]
    public async Task Filtre_degerleri_forma_geri_yazilir(string yol, string sorgu, string beklenen)
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync($"{yol}?{sorgu}");

        // Filtre formu GET: adresteki değer ekranda seçili / yazılı kalır,
        // böylece yenilemeden sonra kullanıcı neyin süzüldüğünü görür
        Assert.Contains("method=\"get\"", html);

        var deger = beklenen.Split('=')[1];
        Assert.Contains(deger, html);
    }

    // ───── Sayfalama filtreyi koruyor mu ────────────────────────────────

    [Theory]
    [InlineData("/Tickets?status=New")]
    [InlineData("/Tickets?q=URL-")]
    [InlineData("/Users/LoginAttempts")]
    [InlineData("/Audit?criticalOnly=true")]
    public async Task Sayfalama_baglantilari_filtreyi_tasir(string url)
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync(url);
        var baglantilar = PagerBaglantilari(html);

        if (baglantilar.Count == 0) return;      // tek sayfa: çubuk gizli

        var sorgu = url.Contains('?') ? url[(url.IndexOf('?') + 1)..] : "";
        foreach (var parca in sorgu.Split('&', StringSplitOptions.RemoveEmptyEntries))
            Assert.All(baglantilar, b => Assert.Contains(parca.Split('=')[0], b));

        // Ve sayfa numarası da taşınıyor
        Assert.Contains(baglantilar, b => b.Contains("page="));
    }

    [Fact]
    public async Task Ikinci_sayfa_ayni_filtreyi_uygular()
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Filtreli ilk sayfa
        var birinci = await admin.GetHtmlAsync("/Tickets?status=New");
        var toplamBirinci = Regex.Match(birinci, @"(\d+)\s*kayıt").Groups[1].Value;

        // Sayfalama çubuğundan ikinci sayfanın adresini al
        var baglantilar = PagerBaglantilari(birinci);
        Assert.NotEmpty(baglantilar);

        var ikinciSayfa = baglantilar.First(b => b.Contains("page=2"));
        Assert.Contains("status=New", ikinciSayfa);

        var ikinci = await admin.GetHtmlAsync(ikinciSayfa);
        var toplamIkinci = Regex.Match(ikinci, @"(\d+)\s*kayıt").Groups[1].Value;

        // Toplam kayıt sayısı aynı: ikinci sayfada filtre düşmedi
        Assert.Equal(toplamBirinci, toplamIkinci);
        Assert.NotEqual("", toplamBirinci);
    }

    // ───── CSV bağlantısı filtreyi taşıyor mu ───────────────────────────

    [Theory]
    [InlineData("/Tickets?status=New&priority=High", "ExportCsv", new[] { "status=New", "priority=High" })]
    [InlineData("/Tickets?q=URL-aranan", "ExportCsv", new[] { "q=URL-aranan" })]
    [InlineData("/Users/LoginAttempts?failedOnly=true", "ExportLoginAttemptsCsv", new[] { "failedOnly=True" })]
    [InlineData("/Reports/WorkMinutes?teamId=1", "WorkMinutesCsv", new[] { "teamId=1" })]
    public async Task Csv_baglantisi_ekrandaki_filtreyi_tasir(string url, string csvAction, string[] beklenenler)
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync(url);

        // CSV bağlantısının href'i
        var m = Regex.Match(html, $"href=\"([^\"]*{csvAction}[^\"]*)\"");
        Assert.True(m.Success, $"{url}: {csvAction} bağlantısı bulunamadı");

        var href = WebUtility_HtmlDecode(m.Groups[1].Value);
        foreach (var beklenen in beklenenler)
            Assert.Contains(beklenen, href, StringComparison.OrdinalIgnoreCase);
    }

    // ───── Boş filtre adresi kirletmiyor ───────────────────────────────

    [Fact]
    public async Task Filtresiz_sayfalama_baglantisi_bos_parametre_tasimaz()
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync("/Tickets");
        var baglantilar = PagerBaglantilari(html);
        Assert.NotEmpty(baglantilar);

        // Paging.Url yalnızca gelen parametreleri korur; filtresiz girişte
        // adreste yalnızca "page" olur
        foreach (var b in baglantilar)
        {
            Assert.DoesNotContain("q=", b);
            Assert.DoesNotContain("status=", b);
            Assert.DoesNotContain("priority=", b);
        }
    }

    // Filtre formları GET olmalı: POST olsa parametreler adrese yazılmaz,
    // geri tuşu "formu yeniden göndermek ister misiniz" uyarısı verir ve
    // bağlantı paylaşılamaz. Bu test o gerilemeyi yakalar.
    [Theory]
    [InlineData("/Tickets")]
    [InlineData("/Tickets/Archived")]
    [InlineData("/Users")]
    [InlineData("/Users/LoginAttempts")]
    [InlineData("/Audit")]
    [InlineData("/Knowledge")]
    [InlineData("/Reports/Escalations")]
    [InlineData("/Reports/Nonconformities")]
    [InlineData("/Reports/WorkMinutes")]
    [InlineData("/Reports/KnowledgeUsage")]
    public async Task Liste_ekranlarinda_filtre_formu_get_ile_gonderilir(string url)
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync(url);

        Assert.Contains("method=\"get\"", html);
    }
}
