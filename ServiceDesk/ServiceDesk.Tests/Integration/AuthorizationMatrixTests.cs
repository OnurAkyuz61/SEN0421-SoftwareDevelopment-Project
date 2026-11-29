using System.Net;

namespace ServiceDesk.Tests.Integration;

// YETKİ MATRİSİ: her controller için anonim / User / Agent / Admin kullanıcının
// aldığı yanıt.
//
//   200  sayfa / veri açıldı
//   302  sayfa uçları: oturum yoksa girişe, rol yetmiyorsa kullanıcının kendi
//        ana sayfasına yönlendirme (AuthorizeRole)
//   401  JSON uçları: oturum yok (ApiAuthorizeRole)
//   403  JSON uçları: oturum var, rol yetmiyor
//   404  kayıt yok ya da kullanıcının kapsamı dışında (başkasının talebi)
public class AuthorizationMatrixTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public AuthorizationMatrixTests(ServiceDeskFactory factory) => _f = factory;

    // Adres | anonim | User | Agent | Admin
    private IEnumerable<(string Url, int Anon, int User, int Agent, int Admin)> Matris() => new[]
    {
        // Yönetim paneli (Agent + Admin)
        ("/Dashboard",                       302, 302, 200, 200),
        ("/Tickets",                         302, 302, 200, 200),
        ("/Tickets/Archived",                302, 302, 200, 200),
        ("/Approvals",                       302, 302, 200, 200),
        ("/Nonconformities",                 302, 302, 200, 200),
        ("/Surveys",                         302, 302, 200, 200),
        ("/Users",                           302, 302, 200, 200),
        ("/Reports/Escalations",             302, 302, 200, 200),
        ("/Chatbot/Unanswered",              302, 302, 200, 200),

        // Yalnızca yönetici
        ("/Users/LoginAttempts",             302, 302, 302, 200),
        ("/Catalog",                         302, 302, 302, 200),
        ("/EscalationRules",                 302, 302, 302, 200),
        ("/ApprovalChainRules",              302, 302, 302, 200),
        ("/Audit",                           302, 302, 302, 200),
        ("/MessageQueue",                    302, 302, 302, 200),

        // Oturum açmış herkes
        ("/Portal",                          302, 200, 200, 200),
        ("/Portal/Create",                   302, 200, 200, 200),
        ("/Knowledge",                       302, 200, 200, 200),
        ("/Notifications",                   302, 200, 200, 200),
        ("/Profile",                         302, 200, 200, 200),
        ("/Chatbot/Sla",                     302, 200, 200, 200),

        // JSON uçları
        ("/api/portal/tickets",              401, 200, 200, 200),
        ("/api/enums",                       401, 200, 200, 200),
        ("/api/search/articles?q=vpn",       401, 200, 200, 200),
        ("/api/agents/workload",             401, 403, 200, 200),
        ("/api/reports/sla-by-department",   401, 403, 200, 200),
        ("/api/sla/policies",                401, 403, 403, 200),

        // Kayıt yok / kapsam dışı
        ("/Tickets/Details/999999",          302, 302, 404, 404),
        ("/Knowledge/Details/999999",        302, 404, 404, 404),
        ($"/Portal/Details/{_f.OtherUsersTicketId}", 302, 404, 404, 404),

        // Karşılama sayfası: oturum açmış kullanıcı kendi alanına gider
        ("/",                                200, 302, 302, 302),
    };

    [Fact]
    public async Task Her_rol_icin_beklenen_durum_kodu_doner()
    {
        // OtherUsersTicketId seed'den gelir: önce uygulama ayağa kalksın
        using var anonim = TestBrowser.Anonymous(_f);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var hatalar = new List<string>();

        foreach (var (url, beklenenAnon, beklenenUser, beklenenAgent, beklenenAdmin) in Matris())
        {
            foreach (var (rol, browser, beklenen) in new[]
                     {
                         ("anonim", anonim, beklenenAnon),
                         ("User", user, beklenenUser),
                         ("Agent", agent, beklenenAgent),
                         ("Admin", admin, beklenenAdmin)
                     })
            {
                var res = await browser.Client.GetAsync(url);
                var kod = (int)res.StatusCode;
                if (kod != beklenen)
                    hatalar.Add($"{url} [{rol}] beklenen {beklenen}, gelen {kod} {res.Location()}");
            }
        }

        Assert.True(hatalar.Count == 0, "Yetki matrisi uyuşmadı:\n" + string.Join("\n", hatalar));
    }

    [Fact]
    public async Task Yetkisiz_sayfa_kullaniciyi_kendi_alanina_yonlendirir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        Assert.Equal("/Portal", (await user.Client.GetAsync("/Dashboard")).Location());
        Assert.Equal("/Dashboard", (await agent.Client.GetAsync("/Catalog")).Location());
    }

    [Fact]
    public async Task Oturumsuz_sayfa_girise_doner_adresi_ile_yonlendirir()
    {
        using var anonim = TestBrowser.Anonymous(_f);

        var res = await anonim.Client.GetAsync("/Tickets");

        Assert.Equal("/Account/Login", res.Location());
        Assert.Contains("returnUrl=%2FTickets", res.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Json_ucu_yetkisizlikte_turkce_hata_govdesi_doner()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var (status, body) = await user.GetJsonAsync("/api/sla/policies");

        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal("Bu işlem için yetkiniz yok.", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Portal_api_yalnizca_kullanicinin_kendi_taleplerini_doner()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var (status, body) = await user.GetJsonAsync("/api/portal/tickets");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.DoesNotContain(body.GetProperty("items").EnumerateArray(),
            t => t.GetProperty("id").GetInt32() == _f.OtherUsersTicketId);
    }
}
