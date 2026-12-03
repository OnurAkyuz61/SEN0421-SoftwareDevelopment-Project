using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using ServiceDesk.Filters;
using ServiceDesk.Models;

namespace ServiceDesk.Tests;

// SDS-308 · YETKİ MATRİSİNİN KOD TARAFI.
//
// Integration/AuthorizationMatrixTests gerçek HTTP isteğiyle "ne oluyor"
// sorusunu yanıtlıyor. Burada ise matrisin kaynağı denetleniyor: her
// controller action'ı için yürürlükteki rol kümesi reflection ile çıkarılır.
//
// İki şey kalıcılaşır:
//   1) Yetki kontrolü OLMAYAN bir action eklenirse test kırılır. İstisnalar
//      (giriş, davet kabulü, şifre sıfırlama, hata sayfası) tek tek ve
//      gerekçesiyle aşağıda yazılı.
//   2) Rol kümesi beklenenden geniş/dar olursa test kırılır: controller
//      sınıfının varsayılanı ve action düzeyindeki her istisna listelidir.
public class AuthorizationCoverageTests
{
    // Oturum gerektirmeyen uçlar: hepsi giriş / hesap kurtarma akışının
    // parçası ya da herkese açık karşılama / hata ekranı.
    private static readonly Dictionary<string, string> AnonimIzinli = new()
    {
        ["HomeController.Index"] = "Karşılama sayfası",
        ["HomeController.Error"] = "Hata ekranı (UseStatusCodePagesWithReExecute)",
        ["AccountController.Login"] = "Giriş ekranı",
        ["AccountController.DevLogin"] = "Yalnızca Development + loopback ([DevelopmentOnly])",
        ["AccountController.Logout"] = "Çıkış: oturumu olmayan için de zararsız",
        ["AccountController.OtpChannel"] = "Giriş akışının 2. adımı (şifre doğrulandı, oturum yok)",
        ["AccountController.OtpVerify"] = "Giriş akışının 3. adımı",
        ["AccountController.ResendOtp"] = "Giriş akışı: kodu yeniden gönder",
        ["AccountController.AcceptInvite"] = "Davetli hesabını kurar; yetki token ile",
        ["AccountController.ForgotPassword"] = "Şifre sıfırlama isteği",
        ["AccountController.ResetPassword"] = "Şifre sıfırlama: yetki token ile",
    };

    // Controller sınıfının varsayılan rol kümesi.
    // Boş dizi = [AuthorizeRole] (giriş yapmış herkes).
    private static readonly Dictionary<string, UserRole[]> ControllerVarsayilani = new()
    {
        ["AgentsApiController"] = new[] { UserRole.Agent, UserRole.Admin },
        ["ApprovalChainRulesController"] = new[] { UserRole.Admin },
        ["ApprovalsController"] = new[] { UserRole.Agent, UserRole.Admin },
        ["AttachmentsController"] = Array.Empty<UserRole>(),
        ["AuditController"] = new[] { UserRole.Admin },
        ["CatalogController"] = new[] { UserRole.Admin },
        ["ChatbotController"] = Array.Empty<UserRole>(),
        ["DashboardController"] = new[] { UserRole.Agent, UserRole.Admin },
        ["EnumsController"] = Array.Empty<UserRole>(),
        ["EscalationRulesController"] = new[] { UserRole.Admin },
        ["KnowledgeController"] = Array.Empty<UserRole>(),
        ["MessageQueueController"] = new[] { UserRole.Admin },
        ["NonconformitiesController"] = new[] { UserRole.Agent, UserRole.Admin },
        ["NotificationsController"] = Array.Empty<UserRole>(),
        ["PortalApiController"] = Array.Empty<UserRole>(),
        ["PortalController"] = Array.Empty<UserRole>(),
        ["ProfileController"] = Array.Empty<UserRole>(),
        ["ReportsApiController"] = new[] { UserRole.Agent, UserRole.Admin },
        ["ReportsController"] = new[] { UserRole.Agent, UserRole.Admin },
        ["SearchApiController"] = Array.Empty<UserRole>(),
        ["SlaAdminController"] = new[] { UserRole.Admin },
        ["SlaCalendarsController"] = new[] { UserRole.Admin },
        ["SlaPoliciesController"] = new[] { UserRole.Admin },
        ["SurveysController"] = new[] { UserRole.Agent, UserRole.Admin },
        ["TicketsController"] = new[] { UserRole.Agent, UserRole.Admin },
        ["UsersController"] = new[] { UserRole.Agent, UserRole.Admin },
    };

    // Action düzeyinde sınıf varsayılanından AYRILAN uçlar.
    // Yeni bir istisna eklenirse (veya buradaki biri kaldırılırsa) test kırılır.
    private static readonly Dictionary<string, UserRole[]> ActionIstisnalari = new()
    {
        // Oturum tazeleme: giriş yapmış herkes
        ["AccountController.KeepAlive"] = Array.Empty<UserRole>(),

        // Vekalet yönetimi yalnızca yöneticide
        ["ApprovalsController.Delegations"] = new[] { UserRole.Admin },
        ["ApprovalsController.Delegate"] = new[] { UserRole.Admin },
        ["ApprovalsController.Revoke"] = new[] { UserRole.Admin },

        // Chatbot'un cevaplayamadığı sorular: kalite ekibi işi
        ["ChatbotController.Unanswered"] = new[] { UserRole.Agent, UserRole.Admin },
        ["ChatbotController.Resolve"] = new[] { UserRole.Agent, UserRole.Admin },

        // Bilgi bankası: okuma herkese, yazma destek/yönetici, yayın kararı yönetici
        ["KnowledgeController.Edit"] = new[] { UserRole.Agent, UserRole.Admin },
        ["KnowledgeController.Submit"] = new[] { UserRole.Agent, UserRole.Admin },
        ["KnowledgeController.Approve"] = new[] { UserRole.Admin },
        ["KnowledgeController.Reject"] = new[] { UserRole.Admin },
        ["KnowledgeController.Revert"] = new[] { UserRole.Agent, UserRole.Admin },
        ["KnowledgeController.Revision"] = new[] { UserRole.Agent, UserRole.Admin },
        ["KnowledgeController.LinkToTicket"] = new[] { UserRole.Agent, UserRole.Admin },

        // Anket şablonları yönetim ayarı
        ["SurveysController.Templates"] = new[] { UserRole.Admin },
        ["SurveysController.SaveTemplate"] = new[] { UserRole.Admin },
        ["SurveysController.Activate"] = new[] { UserRole.Admin },
        ["SurveysController.Deactivate"] = new[] { UserRole.Admin },
        ["SurveysController.Questions"] = new[] { UserRole.Admin },
        ["SurveysController.AddQuestion"] = new[] { UserRole.Admin },
        ["SurveysController.MoveQuestion"] = new[] { UserRole.Admin },
        ["SurveysController.ToggleQuestion"] = new[] { UserRole.Admin },

        // Talep arşivi geri alınamaz kayıt işlemi
        ["TicketsController.SoftDelete"] = new[] { UserRole.Admin },
        ["TicketsController.Restore"] = new[] { UserRole.Admin },

        // Kullanıcı yönetimi: liste destek personeline açık, geri kalan yönetici
        ["UsersController.LoginAttempts"] = new[] { UserRole.Admin },
        ["UsersController.ExportLoginAttemptsCsv"] = new[] { UserRole.Admin },
        ["UsersController.ImportCsv"] = new[] { UserRole.Admin },
        ["UsersController.ImportCsvTemplate"] = new[] { UserRole.Admin },
        ["UsersController.Invite"] = new[] { UserRole.Admin },
        ["UsersController.Edit"] = new[] { UserRole.Admin },
        ["UsersController.Anonymize"] = new[] { UserRole.Admin },
        ["UsersController.ForceLogout"] = new[] { UserRole.Admin },
        ["UsersController.SetActive"] = new[] { UserRole.Admin },
    };

    private static IEnumerable<(Type Controller, MethodInfo Action)> Actions() =>
        typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract
                        && !t.IsDefined(typeof(NonControllerAttribute), true))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName && !m.IsDefined(typeof(NonActionAttribute), true))
                .Select(m => (t, m)))
            .OrderBy(x => x.t.Name).ThenBy(x => x.m.Name);

    // Action'a uygulanan AuthorizeRole (yoksa controller'ın); null = yetki kontrolü yok
    public static AuthorizeRoleAttribute? Effective(Type controller, MethodInfo action) =>
        action.GetCustomAttributes<AuthorizeRoleAttribute>(true).FirstOrDefault()
        ?? controller.GetCustomAttributes<AuthorizeRoleAttribute>(true).FirstOrDefault();

    private static UserRole[] Roles(AuthorizeRoleAttribute attr) =>
        (UserRole[])(typeof(AuthorizeRoleAttribute)
            .GetField("_allowed", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(attr) ?? Array.Empty<UserRole>());

    private static string Key(Type c, MethodInfo m) => $"{c.Name}.{m.Name}";

    [Fact]
    public void Denetlenecek_action_bulunuyor() =>
        Assert.True(Actions().Count() >= 100,
            "Controller'lar bulunamadı; test yanlış derlemeye bakıyor olabilir.");

    // (2) Yetki kontrolü hiç olmayan action, listede gerekçesi yazılı
    // olanlar dışında bulunmamalı.
    [Fact]
    public void Yetki_kontrolu_olmayan_action_yalnizca_izinli_listede()
    {
        var korumasiz = Actions()
            .Where(x => Effective(x.Controller, x.Action) == null)
            .Select(x => Key(x.Controller, x.Action))
            .Distinct()
            .OrderBy(k => k)
            .ToList();

        Assert.Equal(AnonimIzinli.Keys.OrderBy(k => k).ToList(), korumasiz);
    }

    // (1) Her controller'ın sınıf düzeyindeki varsayılanı beklenen küme mi?
    [Fact]
    public void Controller_varsayilan_rol_kumeleri_beklenen_gibi()
    {
        var gercek = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract
                        && !t.IsDefined(typeof(NonControllerAttribute), true))
            .Where(t => t.GetCustomAttributes<AuthorizeRoleAttribute>(true).Any())
            .ToDictionary(t => t.Name,
                t => Roles(t.GetCustomAttributes<AuthorizeRoleAttribute>(true).First()).OrderBy(r => r).ToArray());

        var beklenen = ControllerVarsayilani
            .ToDictionary(kv => kv.Key, kv => kv.Value.OrderBy(r => r).ToArray());

        Assert.Equal(beklenen.Keys.OrderBy(k => k), gercek.Keys.OrderBy(k => k));
        foreach (var (ad, roller) in beklenen)
            Assert.Equal(roller, gercek[ad]);
    }

    // Action düzeyindeki her istisna listede ve listedeki her istisna kodda
    [Fact]
    public void Action_duzeyindeki_istisnalar_listeyle_birebir()
    {
        var gercek = new SortedDictionary<string, UserRole[]>();

        foreach (var (controller, action) in Actions())
        {
            var ownAttr = action.GetCustomAttributes<AuthorizeRoleAttribute>(true).FirstOrDefault();
            if (ownAttr == null) continue;

            var sinif = controller.GetCustomAttributes<AuthorizeRoleAttribute>(true).FirstOrDefault();
            var kendi = Roles(ownAttr).OrderBy(r => r).ToArray();
            var sinifRolleri = sinif == null ? null : Roles(sinif).OrderBy(r => r).ToArray();

            if (sinifRolleri != null && kendi.SequenceEqual(sinifRolleri)) continue;   // istisna değil
            gercek[Key(controller, action)] = kendi;
        }

        var beklenen = ActionIstisnalari
            .ToDictionary(kv => kv.Key, kv => kv.Value.OrderBy(r => r).ToArray());

        Assert.Equal(beklenen.Keys.OrderBy(k => k).ToList(), gercek.Keys.ToList());
        foreach (var (ad, roller) in beklenen)
            Assert.Equal(roller, gercek[ad]);
    }

    // JSON uçları 302 yönlendirme döndürmemeli: api/* altındaki her controller
    // ApiAuthorizeRole kullanır (401/403 + ApiError gövdesi).
    [Fact]
    public void Api_controllerlari_api_yetki_suzgecini_kullanir()
    {
        var hatalar = typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract
                        && t.IsDefined(typeof(ApiControllerAttribute), true))
            .Where(t => !t.GetCustomAttributes<AuthorizeRoleAttribute>(true)
                           .Any(a => a is ApiAuthorizeRoleAttribute))
            .Select(t => t.Name)
            .ToList();

        Assert.True(hatalar.Count == 0,
            "ApiAuthorizeRole kullanmayan API controller'ı: " + string.Join(", ", hatalar));
    }
}
