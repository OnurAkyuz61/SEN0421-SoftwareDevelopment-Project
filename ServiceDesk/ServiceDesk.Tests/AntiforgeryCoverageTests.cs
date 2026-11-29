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
}
