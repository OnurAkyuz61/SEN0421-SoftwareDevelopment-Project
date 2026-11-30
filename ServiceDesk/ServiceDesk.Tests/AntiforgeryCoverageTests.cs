using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ServiceDesk.Tests;

// CSRF KORUMASI DENETİMİ.
//
// Durum değiştiren her uç (POST / PUT / PATCH) iki yoldan biriyle korunmalı:
//   1) [ValidateAntiForgeryToken] — HTML formları
//   2) JSON gövde kuralı — [FromBody] parametre ya da [ApiController] altında
//      karmaşık türde parametre. Tarayıcı başka bir siteden application/json
//      gövdeli isteği ön kontrol (CORS) olmadan gönderemez.
// DELETE uçları kapsam dışı: HTML formu DELETE gönderemez, fetch ile
// gönderilen DELETE de ön kontrole takılır.
//
// Yeni eklenen bir uç kuralı unutursa bu test adını vererek kırmızıya döner.
public class AntiforgeryCoverageTests
{
    private static readonly Type[] WriteVerbs =
        { typeof(HttpPostAttribute), typeof(HttpPutAttribute), typeof(HttpPatchAttribute) };

    private static IEnumerable<(Type Controller, MethodInfo Action)> WriteActions(Assembly assembly) =>
        assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes(true).Any(a => WriteVerbs.Contains(a.GetType())))
                .Select(m => (t, m)));

    public static bool HasAntiforgery(Type controller, MethodInfo action) =>
        action.IsDefined(typeof(ValidateAntiForgeryTokenAttribute), true)
        || controller.IsDefined(typeof(ValidateAntiForgeryTokenAttribute), true)
        || action.IsDefined(typeof(AutoValidateAntiforgeryTokenAttribute), true)
        || controller.IsDefined(typeof(AutoValidateAntiforgeryTokenAttribute), true);

    public static bool HasJsonBody(Type controller, MethodInfo action)
    {
        var parameters = action.GetParameters();
        if (parameters.Any(p => p.IsDefined(typeof(FromBodyAttribute), true))) return true;

        // [ApiController]: karmaşık türdeki parametre gövdeden (JSON) bağlanır
        return controller.IsDefined(typeof(ApiControllerAttribute), true)
               && parameters.Any(p => IsComplex(p.ParameterType)
                                      && !p.IsDefined(typeof(FromRouteAttribute), true)
                                      && !p.IsDefined(typeof(FromQueryAttribute), true)
                                      && !p.IsDefined(typeof(FromFormAttribute), true));
    }

    private static bool IsComplex(Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return !(t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal)
                 || t == typeof(DateTime) || t == typeof(Guid) || t == typeof(CancellationToken)
                 || typeof(IFormFile).IsAssignableFrom(t) || typeof(IEnumerable<IFormFile>).IsAssignableFrom(t));
    }

    [Fact]
    public void Denetlenecek_uclar_bulunuyor() =>
        Assert.True(WriteActions(typeof(Program).Assembly).Count() >= 50,
            "Controller'lar bulunamadı; test yanlış derlemeye bakıyor olabilir.");

    [Fact]
    public void Tum_yazma_uclari_antiforgery_veya_json_govde_ile_korunur()
    {
        var korumasiz = WriteActions(typeof(Program).Assembly)
            .Where(x => !HasAntiforgery(x.Controller, x.Action) && !HasJsonBody(x.Controller, x.Action))
            .Select(x => $"{x.Controller.Name}.{x.Action.Name}")
            .ToList();

        Assert.True(korumasiz.Count == 0, "Korumasız uçlar: " + string.Join(", ", korumasiz));
    }

    // ───── Kuralın kendisi doğru çalışıyor mu? ───────────────────────────

    public record OrnekGovde(string? Ad);

    // [NonController]: uygulamanın kendisi bu sınıfları uç olarak yayınlamaz
    [NonController]
    public class OrnekController : Controller
    {
        [HttpPost] public IActionResult Korumasiz(int id) => Ok();
        [HttpPost, ValidateAntiForgeryToken] public IActionResult FormIle(int id) => Ok();
        [HttpPost] public IActionResult JsonIle([FromBody] OrnekGovde govde) => Ok();
    }

    [ApiController, NonController]
    public class OrnekApiController : ControllerBase
    {
        [HttpPut] public IActionResult Govdeli(int id, OrnekGovde govde) => Ok();
        [HttpPost] public IActionResult Govdesiz(int id) => Ok();
    }

    [Theory]
    [InlineData(typeof(OrnekController), nameof(OrnekController.Korumasiz), false)]
    [InlineData(typeof(OrnekController), nameof(OrnekController.FormIle), true)]
    [InlineData(typeof(OrnekController), nameof(OrnekController.JsonIle), true)]
    [InlineData(typeof(OrnekApiController), nameof(OrnekApiController.Govdeli), true)]
    [InlineData(typeof(OrnekApiController), nameof(OrnekApiController.Govdesiz), false)]
    public void Kural_korumasiz_ucu_yakalar(Type controller, string action, bool korunuyor)
    {
        var m = controller.GetMethod(action)!;

        Assert.Equal(korunuyor, HasAntiforgery(controller, m) || HasJsonBody(controller, m));
    }

    [Fact]
    public void Ornek_controllerlarda_korumasiz_uc_raporlanir()
    {
        var korumasiz = WriteActions(typeof(AntiforgeryCoverageTests).Assembly)
            .Where(x => !HasAntiforgery(x.Controller, x.Action) && !HasJsonBody(x.Controller, x.Action))
            .Select(x => x.Action.Name)
            .OrderBy(n => n)
            .ToList();

        Assert.Equal(new[] { "Govdesiz", "Korumasiz" }, korumasiz);
    }

    // Antiforgery etiketi YERİNE "JSON gövde" kuralına yaslanan uçların tam
    // listesi. Yeni bir FORM ucu yanlışlıkla bu kümeye düşerse (etiket
    // unutulup karmaşık parametre eklenirse) test adını vererek kırılır;
    // listeye eklenen her uç aynı zamanda gerçekten JSON gövdeli olmalıdır.
    [Fact]
    public void Json_govde_kuraliyla_korunan_uclarin_listesi_sabit()
    {
        var beklenen = new[]
        {
            "ChatbotController.Ask",
            "ChatbotController.Feedback",
            "ChatbotController.Reset",
            "ChatbotController.SuggestTicket",
            "SlaAdminController.AddHoliday",
            "SlaAdminController.CreateCalendar",
            "SlaAdminController.CreatePolicy",
            "SlaAdminController.SetDepartmentCalendar",
            "SlaAdminController.UpdateCalendar",
            "SlaAdminController.UpdatePolicy",
            "TicketsController.BulkAssign",
        };

        var gercek = WriteActions(typeof(Program).Assembly)
            .Where(x => !HasAntiforgery(x.Controller, x.Action) && HasJsonBody(x.Controller, x.Action))
            .Select(x => $"{x.Controller.Name}.{x.Action.Name}")
            .OrderBy(n => n)
            .ToList();

        Assert.Equal(beklenen, gercek);
    }
}

// ───── ÇALIŞMA ZAMANI: koruma gerçekten duruyor mu? ──────────────────────
//
// Yukarıdaki testler etiketin VARLIĞINI denetler. Burada gerçek HTTP isteği
// gönderilir: belirteç olmadan / yanlış belirteçle gelen POST reddedilmeli
// (400) ve hiçbir kayıt değişmemeli.
public class AntiforgeryRuntimeTests : IClassFixture<Integration.ServiceDeskFactory>
{
    private readonly Integration.ServiceDeskFactory _f;

    public AntiforgeryRuntimeTests(Integration.ServiceDeskFactory factory) => _f = factory;

    // Durum değiştiren, farklı controller'lardan seçilmiş form uçları
    public static IEnumerable<object[]> FormUclari() => new[]
    {
        new object[] { "/Account/Logout" },
        new object[] { "/Users/Edit" },
        new object[] { "/Users/SetActive" },
        new object[] { "/Users/Invite" },
        new object[] { "/Users/ImportCsv" },
        new object[] { "/Users/Anonymize" },
        new object[] { "/Users/ForceLogout" },
        new object[] { "/Catalog/SaveCategory" },
        new object[] { "/Catalog/SaveDepartment" },
        new object[] { "/EscalationRules/Edit" },
        new object[] { "/EscalationRules/Toggle" },
        new object[] { "/ApprovalChainRules/Edit" },
        new object[] { "/Approvals/Approve" },
        new object[] { "/Approvals/Delegate" },
        new object[] { "/Tickets/Claim" },
        new object[] { "/Tickets/ChangeStatus" },
        new object[] { "/Tickets/AddComment" },
        new object[] { "/Tickets/SoftDelete" },
        new object[] { "/Portal/Create" },
        new object[] { "/Portal/AddComment" },
        new object[] { "/Portal/Reopen" },
        new object[] { "/Portal/Feedback" },
        new object[] { "/Attachments/Delete" },
        new object[] { "/Knowledge/Edit" },
        new object[] { "/Knowledge/Approve" },
        new object[] { "/Knowledge/Feedback" },
        new object[] { "/Notifications/MarkRead" },
        new object[] { "/Nonconformities/Create" },
        new object[] { "/Nonconformities/Update" },
        new object[] { "/Surveys/SaveTemplate" },
        new object[] { "/Profile/Update" },
        new object[] { "/Profile/ChangePassword" },
        new object[] { "/MessageQueue/Retry" },
        new object[] { "/Account/AcceptInvite" },
        new object[] { "/Account/ForgotPassword" },
        new object[] { "/Account/ResetPassword" },
        new object[] { "/Account/Login" },
        new object[] { "/Account/OtpChannel" },
        new object[] { "/Account/OtpVerify" },
        new object[] { "/Account/ResendOtp" },
    };

    [Theory]
    [MemberData(nameof(FormUclari))]
    public async Task Belirtecsiz_post_reddedilir(string url)
    {
        // Yönetici oturumu: reddin nedeni yetki değil, eksik belirteç olsun
        using var admin = await Integration.TestBrowser.LoginAsync(_f, Integration.ServiceDeskFactory.Admin);

        var res = await admin.Client.PostAsync(url, new FormUrlEncodedContent(
            new[] { new KeyValuePair<string, string>("id", "1") }));

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Theory]
    [MemberData(nameof(FormUclari))]
    public async Task Bozuk_belirtecli_post_reddedilir(string url)
    {
        using var admin = await Integration.TestBrowser.LoginAsync(_f, Integration.ServiceDeskFactory.Admin);

        var res = await admin.Client.PostAsync(url, new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("id", "1"),
            new KeyValuePair<string, string>("__RequestVerificationToken", "uydurma-belirtec")
        }));

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, res.StatusCode);
    }

    // Reddedilen istek veri değiştirmemeli ve kullanıcıya Türkçe açıklama çıkmalı
    [Fact]
    public async Task Belirtecsiz_post_veriyi_degistirmez_ve_turkce_hata_verir()
    {
        using var admin = await Integration.TestBrowser.LoginAsync(_f, Integration.ServiceDeskFactory.Admin);
        var hedef = _f.UserIdOf(Integration.ServiceDeskFactory.Agent);

        var res = await admin.Client.PostAsync("/Users/SetActive", new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("id", hedef.ToString()),
            new KeyValuePair<string, string>("isActive", "false")
        }));

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, res.StatusCode);
        Assert.True(_f.Query(db => db.Users.First(u => u.Id == hedef).IsActive),
            "Antiforgery reddine rağmen hesap pasifleştirildi.");

        var html = System.Net.WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());
        Assert.Contains("İstek anlaşılamadı", html);
        Assert.DoesNotContain("Exception", html);
    }
}
