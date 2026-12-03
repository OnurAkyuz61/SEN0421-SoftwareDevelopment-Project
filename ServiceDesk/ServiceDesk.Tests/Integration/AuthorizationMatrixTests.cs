using System.Net;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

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

        ("/Reports/WorkMinutes",             302, 302, 200, 200),
        ("/Reports/SlaByDepartment",         302, 302, 200, 200),
        ("/Reports/KnowledgeUsage",          302, 302, 200, 200),
        ("/Reports/Nonconformities",         302, 302, 200, 200),
        ("/Reports/ManagementReview",        302, 302, 200, 200),
        ("/Reports/EscalationsCsv",          302, 302, 200, 200),
        ("/Dashboard/ExportMonthlyKpiCsv",   302, 302, 200, 200),
        ("/Knowledge/Edit",                  302, 302, 200, 200),

        // Yalnızca yönetici
        ("/Users/LoginAttempts",             302, 302, 302, 200),
        ("/Users/ExportLoginAttemptsCsv",    302, 302, 302, 200),
        ("/Users/Invite",                    302, 302, 302, 200),
        ("/Users/ImportCsv",                 302, 302, 302, 200),
        ("/Users/ImportCsvTemplate",         302, 302, 302, 200),
        ("/Users/Edit",                      302, 302, 302, 200),
        ("/Catalog",                         302, 302, 302, 200),
        ("/SlaPolicies",                     302, 302, 302, 200),
        ("/SlaPolicies/Edit",                302, 302, 302, 200),
        ("/SlaCalendars",                    302, 302, 302, 200),
        ("/SlaCalendars/Edit",               302, 302, 302, 200),
        ("/EscalationRules",                 302, 302, 302, 200),
        ("/EscalationRules/Edit",            302, 302, 302, 200),
        ("/ApprovalChainRules",              302, 302, 302, 200),
        ("/ApprovalChainRules/Edit",         302, 302, 302, 200),
        ("/Approvals/Delegations",           302, 302, 302, 200),
        ("/Surveys/Templates",               302, 302, 302, 200),
        ("/Audit",                           302, 302, 302, 200),
        ("/Audit/OtpDeliveries",             302, 302, 302, 200),
        ("/MessageQueue",                    302, 302, 302, 200),

        // Oturum açmış herkes
        ("/Portal",                          302, 200, 200, 200),
        ("/Portal/Create",                   302, 200, 200, 200),
        ("/Knowledge",                       302, 200, 200, 200),
        ("/Notifications",                   302, 200, 200, 200),
        ("/Profile",                         302, 200, 200, 200),
        ("/Chatbot/Sla",                     302, 200, 200, 200),
        ("/Notifications/UnreadCount",       302, 200, 200, 200),

        // JSON uçları
        ("/api/portal/tickets",              401, 200, 200, 200),
        ("/api/enums",                       401, 200, 200, 200),
        ("/api/search/articles?q=vpn",       401, 200, 200, 200),
        ("/api/search?q=vpn",                401, 200, 200, 200),
        ("/api/agents/workload",             401, 403, 200, 200),
        ("/api/reports/sla-by-department",   401, 403, 200, 200),
        ("/api/sla/policies",                401, 403, 403, 200),
        ("/api/sla/calendars",               401, 403, 403, 200),
        ("/api/sla/departments",             401, 403, 403, 200),

        // Kayıt yok / kapsam dışı
        ("/Tickets/Details/999999",          302, 302, 404, 404),
        ("/Knowledge/Details/999999",        302, 404, 404, 404),
        ("/Attachments/Get/999999",          302, 404, 404, 404),
        ("/Notifications/Open/999999",       302, 404, 404, 404),
        ($"/Portal/Details/{_f.OtherUsersTicketId}", 302, 404, 404, 404),
        ($"/Portal/DetailsPartial/{_f.OtherUsersTicketId}", 302, 404, 404, 404),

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
        Assert.Equal("/Dashboard", (await agent.Client.GetAsync("/SlaPolicies")).Location());
        Assert.Equal("/Dashboard", (await agent.Client.GetAsync("/SlaCalendars")).Location());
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

    // ───── (1) MENÜDE YALNIZCA YETKİLİ BAĞLANTILAR ───────────────────────

    [Fact]
    public async Task Son_kullanici_menusunde_yonetim_baglantisi_yok()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var portal = await user.GetHtmlAsync("/Portal");

        // Portal menüsünde olması gerekenler
        Assert.Contains("/Portal/Create", portal);
        Assert.Contains("/Knowledge", portal);
        Assert.Contains("/Profile", portal);

        // Yönetim tarafına ait hiçbir bağlantı görünmemeli
        foreach (var yasak in new[]
                 {
                     "/Dashboard", "/Tickets", "/Users", "/Catalog", "/Audit",
                     "/MessageQueue", "/EscalationRules", "/ApprovalChainRules",
                     "/SlaPolicies", "/SlaCalendars",
                     "/Approvals", "/Nonconformities", "/Surveys", "/Reports"
                 })
            Assert.DoesNotContain($"href=\"{yasak}", portal);

        Assert.DoesNotContain("Yönetim Paneli", portal);
    }

    [Fact]
    public async Task Destek_menusunde_yalnizca_yonetici_ekranlari_gizlidir()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var panel = await agent.GetHtmlAsync("/Dashboard");

        // Destek personelinin kullandığı ekranlar
        foreach (var olmali in new[] { "/Tickets", "/Approvals", "/Users", "/Knowledge", "/Reports/Escalations" })
            Assert.Contains($"href=\"{olmali}", panel);

        // Yalnızca yöneticide olanlar menüde görünmemeli
        foreach (var yasak in new[] { "/Catalog", "/Audit", "/MessageQueue", "/EscalationRules", "/SlaPolicies", "/SlaCalendars" })
            Assert.DoesNotContain($"href=\"{yasak}", panel);

        // Giriş denemeleri (hassas güvenlik verisi) listede de görünmemeli
        var kullanicilar = await agent.GetHtmlAsync("/Users");
        Assert.DoesNotContain("/Users/LoginAttempts", kullanicilar);
        Assert.DoesNotContain("Son giriş denemeleri", kullanicilar);
        // Yönetici işlemleri de düğme olarak sunulmaz
        Assert.DoesNotContain("/Users/Invite", kullanicilar);
        Assert.DoesNotContain("/Users/ImportCsv", kullanicilar);
        Assert.DoesNotContain("Anonimleştir", kullanicilar);
    }

    [Fact]
    public async Task Yonetici_menusunde_butun_ekranlar_var()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var panel = await admin.GetHtmlAsync("/Dashboard");

        foreach (var olmali in new[]
                 {
                     "/Dashboard", "/Tickets", "/Approvals", "/Users", "/Catalog",
                     "/Audit", "/MessageQueue", "/EscalationRules", "/SlaPolicies",
                     "/SlaCalendars", "/Knowledge"
                 })
            Assert.Contains($"href=\"{olmali}", panel);

        var kullanicilar = await admin.GetHtmlAsync("/Users");
        Assert.Contains("/Users/Invite", kullanicilar);
        Assert.Contains("/Users/ImportCsv", kullanicilar);
        Assert.Contains("/Users/LoginAttempts", kullanicilar);
    }

    // ───── (3) BAŞKASININ KAYDINA AİT ID İLE İSTEK ───────────────────────

    // Seed'e bu testler için iki ek konur:
    //   • başkasının talebine bağlı bir ek dosya
    //   • KULLANICININ KENDİ talebindeki iç nota bağlı bir ek dosya
    // Kayıtlar yalnızca bu sınıfın veritabanında (IClassFixture) oluşur.
    private (int OtherTicketAttachment, int MyInternalAttachment, int MyTicketId) KapsamKayitlari()
    {
        return _f.Query(db =>
        {
            var mevcut = db.Attachments.IgnoreQueryFilters()
                .Where(a => a.FileName.StartsWith("kapsam-"))
                .ToList();

            if (mevcut.Count == 2)
            {
                var baskasi = mevcut.Single(a => a.FileName == "kapsam-baskasinin.pdf");
                var ic = mevcut.Single(a => a.FileName == "kapsam-icnot.pdf");
                return (baskasi.Id, ic.Id, ic.TicketId);
            }

            var benimId = db.Users.Single(u => u.Email == ServiceDeskFactory.User.Email).Id;
            var agentId = db.Users.Single(u => u.Email == ServiceDeskFactory.Agent.Email).Id;

            var benimTalep = new Ticket
            {
                Title = "Kapsam testi talebi", Description = "Kendi talebim.",
                Type = TicketType.Incident, Priority = Priority.Low, CategoryId = 2,
                RequesterId = benimId, RequesterName = "Test Kullanici",
                Status = TicketStatus.New, ApprovalStatus = ApprovalStatus.NotRequired,
                CreatedAt = DateTime.UtcNow, SlaDueAt = DateTime.UtcNow.AddDays(1)
            };
            db.Tickets.Add(benimTalep);
            db.SaveChanges();
            benimTalep.Number = Ui.BuildTicketNumber(benimTalep);

            var icNot = new TicketComment
            {
                TicketId = benimTalep.Id, AuthorId = agentId, IsInternal = true,
                Body = "GIZLI-IC-NOT: müşteriye gösterilmez.", CreatedAt = DateTime.UtcNow
            };
            db.TicketComments.Add(icNot);
            db.SaveChanges();

            var baskasininEki = new Attachment
            {
                TicketId = _f.OtherUsersTicketId, FileName = "kapsam-baskasinin.pdf",
                StoredFileName = Guid.NewGuid().ToString("N") + ".pdf",
                ContentType = "application/pdf", Size = 10, UploadedById = _f.UserIdOf(ServiceDeskFactory.OtherUser),
                UploadedAt = DateTime.UtcNow, ScanStatus = AttachmentScanStatus.Clean
            };
            var icNotEki = new Attachment
            {
                TicketId = benimTalep.Id, CommentId = icNot.Id, FileName = "kapsam-icnot.pdf",
                StoredFileName = Guid.NewGuid().ToString("N") + ".pdf",
                ContentType = "application/pdf", Size = 10, UploadedById = agentId,
                UploadedAt = DateTime.UtcNow, ScanStatus = AttachmentScanStatus.Clean
            };
            db.Attachments.AddRange(baskasininEki, icNotEki);
            db.SaveChanges();

            return (baskasininEki.Id, icNotEki.Id, benimTalep.Id);
        });
    }

    [Fact]
    public async Task Kullanici_baskasinin_talebini_ve_ekini_acamaz()
    {
        var (baskasininEk, _, _) = KapsamKayitlari();
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        // Talep detayı (tam sayfa ve popup parçası) ve ek dosya: hepsi 404
        foreach (var url in new[]
                 {
                     $"/Portal/Details/{_f.OtherUsersTicketId}",
                     $"/Portal/DetailsPartial/{_f.OtherUsersTicketId}",
                     $"/Attachments/Get/{baskasininEk}",
                     $"/Attachments/Get/{baskasininEk}?download=true"
                 })
        {
            var res = await user.Client.GetAsync(url);
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
            var govde = await res.Content.ReadAsStringAsync();
            Assert.DoesNotContain("kapsam-baskasinin.pdf", govde);
            Assert.DoesNotContain("yazici", govde.ToLowerInvariant());
        }
    }

    // "Bulunamadı" ile "yetkin yok" aynı yanıt: ek numarası denenerek
    // başkasının dosyasının VARLIĞI yoklanamaz.
    [Fact]
    public async Task Yetkisiz_ek_ile_olmayan_ek_ayni_yaniti_verir()
    {
        var (baskasininEk, _, _) = KapsamKayitlari();
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var yetkisiz = await user.Client.GetAsync($"/Attachments/Get/{baskasininEk}");
        var olmayan = await user.Client.GetAsync("/Attachments/Get/999999");

        Assert.Equal(olmayan.StatusCode, yetkisiz.StatusCode);
        // Takip numarası her istekte farklıdır; onun dışında yanıt birebir aynı
        Assert.Equal(TakipNumarasiz(await olmayan.Content.ReadAsStringAsync()),
                     TakipNumarasiz(await yetkisiz.Content.ReadAsStringAsync()));
    }

    // Takip numarası ve CSP nonce'u her istekte farklıdır
    private static string TakipNumarasiz(string html) =>
        System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(html, "<code>[^<]*</code>", "<code>#</code>"),
            "nonce=\"[^\"]*\"", "nonce=\"#\"");

    [Fact]
    public async Task Kullanici_kendi_talebindeki_ic_notu_ve_ekini_goremez()
    {
        var (_, icNotEk, benimTalep) = KapsamKayitlari();
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        // Kendi talebi açılır ama iç not ve ekinin adı sızmaz
        var detay = await user.GetHtmlAsync($"/Portal/Details/{benimTalep}");
        Assert.Contains("Kapsam testi talebi", detay);
        Assert.DoesNotContain("GIZLI-IC-NOT", detay);
        Assert.DoesNotContain("kapsam-icnot.pdf", detay);

        // Doğrudan indirme de kapalı
        Assert.Equal(HttpStatusCode.NotFound,
            (await user.Client.GetAsync($"/Attachments/Get/{icNotEk}")).StatusCode);
    }

    [Fact]
    public async Task Kullanici_baskasinin_talebine_yazamaz_ve_dosya_ekleyemez()
    {
        KapsamKayitlari();
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var baskasinin = _f.OtherUsersTicketId;

        var yorum = await user.PostFormAsync("/Portal/AddComment", "/Portal",
            ("id", baskasinin.ToString()), ("body", "Araya giriyorum"));
        Assert.Equal(HttpStatusCode.NotFound, yorum.StatusCode);

        var iptal = await user.PostFormAsync("/Portal/RequestCancel", "/Portal",
            ("id", baskasinin.ToString()), ("reason", "iptal olsun"));
        Assert.Equal(HttpStatusCode.NotFound, iptal.StatusCode);

        var yeniden = await user.PostFormAsync("/Portal/Reopen", "/Portal",
            ("id", baskasinin.ToString()), ("reason", "yeniden açılsın"));
        Assert.Equal(HttpStatusCode.NotFound, yeniden.StatusCode);

        Assert.Equal(0, _f.Query(db => db.TicketComments.Count(c => c.TicketId == baskasinin)));
        Assert.Null(_f.Query(db => db.Tickets.AsNoTracking()
            .Single(t => t.Id == baskasinin).CancelRequestedAt));
    }

    [Fact]
    public async Task Kullanici_yonetim_post_uclarini_cagiramaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var hedef = _f.UserIdOf(ServiceDeskFactory.Agent);

        // Kendini yönetici yapma denemesi
        var terfi = await user.PostFormAsync("/Users/Edit", "/Portal",
            ("Id", _f.UserIdOf(ServiceDeskFactory.User).ToString()),
            ("FirstName", "Test"), ("LastName", "Kullanici"),
            ("Email", ServiceDeskFactory.User.Email),
            ("PhoneNumber", ServiceDeskFactory.User.Phone),
            ("Role", UserRole.Admin.ToString()), ("IsActive", "true"));
        Assert.Equal("/Portal", terfi.Location());

        // Başka hesabı pasifleştirme denemesi
        var pasif = await user.PostFormAsync("/Users/SetActive", "/Portal",
            ("id", hedef.ToString()), ("isActive", "false"));
        Assert.Equal("/Portal", pasif.Location());

        Assert.Equal(UserRole.User,
            _f.Query(db => db.Users.AsNoTracking().Single(u => u.Email == ServiceDeskFactory.User.Email).Role));
        Assert.True(_f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == hedef).IsActive));
    }

    // ───── HATA EKRANLARI ────────────────────────────────────────────────

    [Theory]
    [InlineData("/olmayan-bir-sayfa")]
    [InlineData("/Tickets/Details/999999")]
    public async Task Bulunamadi_ekrani_turkce_ve_yonlendirici(string url)
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var res = await admin.Client.GetAsync(url);
        var html = WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Contains("Kayıt bulunamadı", html);
        Assert.Contains("Yönetim paneline dön", html);         // kendi alanına dönüş
        TeknikAyrintiSizmaz(html);
    }

    [Fact]
    public async Task Yetki_hatasi_ekrani_turkce_ve_teknik_ayrinti_sizdirmaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        // 403 ekranı (UseStatusCodePagesWithReExecute ile aynı görünüm)
        var res = await user.Client.GetAsync("/Home/Error?code=403");
        var html = WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Contains("Bu sayfaya erişim yetkiniz yok", html);
        Assert.Contains("yöneticinize başvurun", html);
        Assert.Contains("Taleplerime dön", html);              // son kullanıcının kendi alanı
        TeknikAyrintiSizmaz(html);
    }

    // Sayfa uçlarında yetkisizlik 403 ekranı yerine kullanıcıyı kendi alanına
    // gönderip Türkçe uyarı gösterir (AuthorizeRole.Forbidden).
    //
    // REGRESYON: Mesaj TempData'ya yazılıyordu ama MVC'nin SaveTempDataFilter'ı
    // yetki süzgeci kısa devre yaptığında çalışmadığı için kaydedilmiyordu;
    // kullanıcı hiçbir açıklama görmeden kendi sayfasına atılıyordu.
    [Theory]
    [InlineData("/Users", "/Portal")]
    [InlineData("/Dashboard", "/Portal")]
    [InlineData("/Tickets", "/Portal")]
    public async Task Yetkisiz_sayfada_kullaniciya_turkce_uyari_cikar(string yasakUrl, string anaSayfa)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        Assert.Equal(anaSayfa, (await user.Client.GetAsync(yasakUrl)).Location());

        var sayfa = await user.GetHtmlAsync(anaSayfa);
        Assert.Contains("Bu sayfaya erişim yetkiniz yok", sayfa);
    }

    [Fact]
    public async Task Destek_yonetici_ekranindan_atilirken_de_uyari_gorur()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        Assert.Equal("/Dashboard", (await agent.Client.GetAsync("/Catalog")).Location());
        Assert.Contains("Bu sayfaya erişim yetkiniz yok", await agent.GetHtmlAsync("/Dashboard"));
    }

    // Aynı kısa devre sorunu şifre yenileme süzgecinde de vardı:
    // kullanıcı profile atılıyor ama "neden" yazmıyordu.
    [Fact]
    public async Task Sifre_yenileme_zorunlulugunda_turkce_aciklama_cikar()
    {
        var id = _f.UserIdOf(ServiceDeskFactory.Agent);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        _f.Query(db =>
        {
            db.Users.Single(u => u.Id == id).MustChangePassword = true;
            return db.SaveChanges();
        });
        try
        {
            Assert.Equal("/Profile", (await agent.Client.GetAsync("/Tickets")).Location());
            Assert.Contains("İlk girişte şifrenizi değiştirmeniz gerekiyor",
                await agent.GetHtmlAsync("/Profile"));
        }
        finally
        {
            _f.Query(db =>
            {
                db.Users.Single(u => u.Id == id).MustChangePassword = false;
                return db.SaveChanges();
            });
        }
    }

    [Fact]
    public async Task Giris_yapmamis_kullanici_istedigi_sayfaya_geri_doner()
    {
        using var anonim = TestBrowser.Anonymous(_f);

        // Korumalı sayfa → giriş + returnUrl
        var engel = await anonim.Client.GetAsync("/Tickets/Archived");
        Assert.Equal("/Account/Login", engel.Location());
        Assert.Contains("returnUrl=%2FTickets%2FArchived", engel.Headers.Location!.OriginalString);

        // Girişten sonra istenen sayfaya dönülür
        var r = await anonim.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", ServiceDeskFactory.Agent.Email),
            ("Password", ServiceDeskFactory.Password),
            ("ReturnUrl", "/Tickets/Archived"));
        Assert.Equal("/Account/OtpChannel", r.Location());

        r = await anonim.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));
        Assert.Equal("/Account/OtpVerify", r.Location());

        var kod = _f.Sms.LastCodeFor(ServiceDeskFactory.Agent.Phone);
        r = await anonim.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", kod!));

        Assert.Equal("/Tickets/Archived", r.Location());
    }

    // Açık yönlendirme engeli: returnUrl başka siteye gidemez
    [Fact]
    public async Task Dis_adrese_returnurl_yok_sayilir()
    {
        using var anonim = TestBrowser.Anonymous(_f);

        var r = await anonim.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", ServiceDeskFactory.User.Email),
            ("Password", ServiceDeskFactory.Password),
            ("ReturnUrl", "https://kotu-site.example/calinti"));
        Assert.Equal("/Account/OtpChannel", r.Location());

        r = await anonim.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));
        var kod = _f.Sms.LastCodeFor(ServiceDeskFactory.User.Phone);
        r = await anonim.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", kod!));

        Assert.Equal("/Portal", r.Location());
    }

    private static void TeknikAyrintiSizmaz(string html)
    {
        foreach (var sizma in new[]
                 {
                     "Exception", "StackTrace", "at ServiceDesk.", "Microsoft.EntityFrameworkCore",
                     "SQLite", "SELECT ", "ConnectionString", "DeveloperExceptionPage"
                 })
            Assert.DoesNotContain(sizma, html, StringComparison.OrdinalIgnoreCase);
    }
}
