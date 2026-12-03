using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;
using ServiceDesk.Services.Search;
using ServiceDesk.Services.Approvals;
using ServiceDesk.Services.Chatbot;
using ServiceDesk.Services.Escalations;
using ServiceDesk.Services.Messaging;
using ServiceDesk.Services.Notifications;

// ───── "--seed" ANAHTARI ────────────────────────────────────────────────
// "dotnet run -- --seed" uygulamayı başlatmadan yalnızca örnek veriyi üretir
// ve çıkar; reset-demo script'i bu yolu kullanır. Bayrak host'un
// yapılandırma sağlayıcısına geçmesin diye argümanlardan ayıklanır.
var seedOnly = args.Contains("--seed");
var hostArgs = args.Where(a => a != "--seed").ToArray();

// ───── KÜLTÜR: tr-TR (SDS-350 / SDS-302) ────────────────────────────────
// Uygulama kültürü SABİTLENİR. Daha önce sunucunun / geliştirici
// bilgisayarının işletim sistemi dili geçerliydi: aynı ekran bir makinede
// "1.234,5" ve "Aralık", başka makinede "1,234.5" ve "December" basıyordu.
// Model bağlama da aynı kültürü kullanır, yani sayı ve tarih girişleri
// Türkçe biçimde (virgüllü ondalık) kabul edilir.
//
// DİKKAT: bu yalnızca BİÇİMLENDİRME ve GİRDİ ayrıştırmasıdır. Tarihler
// veritabanında UTC saklanmaya devam eder; saat dilimi çevrimi
// AppTime.ToLocal'ın işidir (Ui.TarihSaat vb.).
var trTR = new System.Globalization.CultureInfo("tr-TR");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = trTR;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = trTR;

var builder = WebApplication.CreateBuilder(hostArgs);

// ───── GÜNLÜK DOSYASI ────────────────────────────────────────────────────
// Logs/servicedesk-YYYYMMDD.log; her satırda hata sayfasındaki "takip
// numarası" ile eşleşen izleme kodu bulunur (bkz. FileLogging.cs).
// Ayarlar appsettings.json → "FileLogging".
builder.AddServiceDeskFileLogging();

// Yanıtlarda "Server: Kestrel" başlığı gönderilmez (sunucu yazılımı ifşa edilmez)
builder.WebHost.ConfigureKestrel(k => k.AddServerHeader = false);

// ───── GÜVENLİK BAŞLIKLARI (CSP, X-Frame-Options, Referrer-Policy …) ──────
builder.Services.Configure<SecurityHeadersSettings>(
    builder.Configuration.GetSection(SecurityHeadersSettings.Section));

builder.Services.AddControllersWithViews(opt =>
{
    // Şifre süresi dolunca profil dışına çıkışı engeller (Auth:PasswordMaxAgeDays)
    opt.Filters.AddService<ServiceDesk.Filters.PasswordExpiryFilter>();

    // İngilizce arayüzde CSV başlık satırı İngilizce (bkz. CsvHeaderLanguageFilter)
    opt.Filters.Add(new ServiceDesk.Filters.CsvHeaderLanguageFilter());

    // Model bağlama hataları Türkçe (bkz. TurkishValidation): arayüz Türkçe
    // olduğu hâlde .NET'in varsayılan metinleri İngilizceydi
    opt.UseTurkishMessages();
});

// Doğrulama metinlerinin Türkçeleştirilmesi (TurkishValidation). Ayrı bir
// Configure çağrısı: MVC'nin kendi sağlayıcıları AddControllersWithViews
// içinde kaydedildiği için listeye onlardan SONRA eklenmesi gerekiyor —
// istemci tarafı "zorunlu alan" metni MVC'nin sağlayıcısı çalıştıktan sonra
// üretiliyor.
builder.Services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(opt =>
    opt.ModelMetadataDetailsProviders.Add(new TurkishValidation.TurkishMessageProvider()));
builder.Services.Configure<Microsoft.AspNetCore.Mvc.MvcViewOptions>(opt =>
    opt.ClientModelValidatorProviders.Add(new TurkishValidation.TurkishImplicitRequiredProvider()));
builder.Services.AddScoped<ServiceDesk.Filters.PasswordExpiryFilter>();
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
// ───── EK DOSYALAR (Uploads/) ────────────────────────────────────────────
// Boyut sınırları ve kota appsettings.json → "Uploads" bölümünden gelir.
builder.Services.Configure<UploadSettings>(builder.Configuration.GetSection(UploadSettings.Section));
builder.Services.AddSingleton<IAttachmentScanner, LoggingAttachmentScanner>(); // antivirüs stub (loglar)
builder.Services.AddSingleton<FileStorage>(); // talep ekleri (Uploads/ klasörü)
builder.Services.AddScoped<AttachmentQuota>();        // kullanıcı / talep başına depolama kotası
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<SessionRegistry>();       // eşzamanlı oturum kaydı / limiti
builder.Services.AddScoped<CurrentUser>();           // oturumdaki kullanıcı
builder.Services.AddScoped<NotificationService>();   // bildirim okuma / yazma
builder.Services.AddScoped<TicketSlaService>();      // SLA politikası ve hedef tarihler
builder.Services.AddScoped<TeamRoundRobin>();        // ekip bazlı otomatik (sıralı) atama
builder.Services.AddScoped<TeamCapacity>();          // ekip açık talep kotası
builder.Services.AddScoped<DepartmentTransferReassignment>(); // ekip değişince açık talep yeniden atama
builder.Services.AddScoped<InactiveUserTicketRelease>(); // pasifleştirmede açık talepleri bırak
builder.Services.AddScoped<UserAnonymization>();         // KVKK kullanıcı anonimleştirme
builder.Services.AddScoped<AgentWorkloadRanking>();      // destek personeli iş yükü sıralaması
builder.Services.AddScoped<TicketCollaborationService>(); // birleştirme / takipçi / etiket / toplu atama
builder.Services.AddScoped<DepartmentSlaCompliance>();   // birim bazlı SLA uyum raporu
builder.Services.AddScoped<KpiService>();            // dönemsel gösterge hesabı
builder.Services.AddScoped<ManagementReviewService>();// yönetim gözden geçirme paketi (md. 9.3, salt okuma)
builder.Services.AddScoped<SearchService>();         // bilgi bankası / talep / global arama
// Uygunsuzluk eşikleri (ortalama + kritik soru puanı) ve termin:
// appsettings.json → "Quality"
builder.Services.Configure<QualitySettings>(builder.Configuration.GetSection(QualitySettings.Section));
builder.Services.AddScoped<NonconformityService>();  // otomatik uygunsuzluk kaydı
builder.Services.AddHostedService<NonconformityReminderService>(); // termin hatırlatma job'ı
builder.Services.AddScoped<LoginAuditService>();     // giriş denetim izi ve deneme sınırı
builder.Services.AddScoped<PasswordHistoryService>(); // şifre geçmişi / tekrar kullanım engeli
builder.Services.AddScoped<PasswordResetService>();   // şifre sıfırlama token akışı
builder.Services.AddScoped<OtpLoginSession>();        // OTP bekleyen giriş session durumu
builder.Services.AddHostedService<PasswordResetCleanupService>(); // süresi dolmuş sıfırlama token temizliği
builder.Services.AddScoped<AuditService>();          // güvenlik / süreç denetim kaydı
builder.Services.AddMemoryCache();

// ───── MESAJLAŞMA (SMS / WhatsApp / e-posta) ─────────────────────────────
// Ayarlar appsettings.json → "Messaging". Gerçek sağlayıcı eklendiğinde
// yalnızca buradaki kayıt değişir; arayüzler (ISmsSender, IWhatsAppSender,
// IEmailSender) sabit kalır.
builder.Services.Configure<MessagingSettings>(builder.Configuration.GetSection(MessagingSettings.Section));
builder.Services.Configure<NotificationSettings>(builder.Configuration.GetSection(NotificationSettings.Section));
builder.Services.Configure<ApprovalSettings>(builder.Configuration.GetSection(ApprovalSettings.Section));
builder.Services.AddSingleton<ISmsSender, LoggingSmsSender>();           // SMS stub (loglar)
builder.Services.AddSingleton<IWhatsAppSender, LoggingWhatsAppSender>(); // WhatsApp stub (loglar)
var emailMode = builder.Configuration[$"{MessagingSettings.Section}:Email:Mode"] ?? "Logging";
if (string.Equals(emailMode, "Smtp", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();      // gerçek SMTP
else
    builder.Services.AddSingleton<IEmailSender, LoggingEmailSender>();   // geliştirme: loga yazar
builder.Services.AddScoped<OtpDeliveryService>();

// ───── BİLDİRİM KUYRUĞU ─────────────────────────────────────────────────
builder.Services.AddSingleton<UnreadCountCache>();      // okunmamış sayaç önbelleği
builder.Services.AddSingleton<MessageQueueSignal>();    // worker'ı uyandırma sinyali
builder.Services.AddScoped<NotificationDispatcher>();   // e-posta / SMS gönderimi + yeniden deneme
builder.Services.AddHostedService<MessageQueueWorker>();// ayrı kuyruk worker'ı
builder.Services.AddHostedService<DailyDigestService>();// günlük özet e-postası

// ───── ESKALASYON VE ONAY ───────────────────────────────────────────────
builder.Services.AddScoped<EscalationService>();        // otomatik + manuel eskalasyon
builder.Services.AddScoped<ApprovalAuthority>();        // vekalet + onay bağlamı
builder.Services.AddScoped<ApprovalChainResolver>();    // zincir kuralı çözümü
builder.Services.AddScoped<ChangeResubmissionService>();// reddedileni düzeltip yeniden gönderme
builder.Services.AddHostedService<ApprovalReminderService>(); // onay hatırlatma job'ı

builder.Services.AddHostedService<SlaMonitorService>();   // dakikada bir SLA taraması
builder.Services.AddHostedService<KpiAggregatorService>();// yarım saatte bir KPI

// ───── MEMNUNİYET ANKETİ ────────────────────────────────────────────────
// Hatırlatma gecikmesi ve anketin doldurulma süresi (TTL) appsettings.json →
// "Survey" bölümünden gelir; PortalController süresi dolan anketi reddeder.
builder.Services.Configure<SurveySettings>(builder.Configuration.GetSection(SurveySettings.Section));
builder.Services.AddHostedService<SurveyReminderService>();   // anket hatırlatma e-postası

// ───── EK DOSYA BAKIM JOB'LARI ──────────────────────────────────────────
// Süreler ve açma / kapama appsettings.json → "Uploads" bölümünden gelir.
builder.Services.AddHostedService<AttachmentRetentionService>();   // saklama süresi dolan ekleri kalıcı sil
builder.Services.AddHostedService<OrphanAttachmentScanService>();  // kaydı olmayan dosyaları raporla

// ───── CHATBOT (yapay zekâ destek asistanı) ─────────────────────────────
// Ayarlar appsettings.json → "Chatbot". Sağlayıcı değişince yalnızca buradaki
// kayıt değişir; arayüz (IChatCompletionClient) sabit kalır.
// API anahtarı: dotnet user-secrets set "Chatbot:ApiKey" "..." veya ortam
// değişkeni Chatbot__ApiKey (appsettings.json'a yazılmaz).
builder.Services.Configure<ChatbotSettings>(builder.Configuration.GetSection(ChatbotSettings.Section));
var chatbotProvider = builder.Configuration[$"{ChatbotSettings.Section}:Provider"] ?? "Logging";
if (string.Equals(chatbotProvider, "OpenAI", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHttpClient<IChatCompletionClient, OpenAiChatClient>();   // gerçek sağlayıcı
else
    builder.Services.AddSingleton<IChatCompletionClient, LoggingChatClient>();  // geliştirme: loga yazar
builder.Services.AddScoped<ChatbotEngine>();      // prompt + RAG + geri düşme
builder.Services.AddSingleton<ChatbotQuota>();    // kullanıcı başına günlük mesaj / token sınırı

// ───── İSTEK SINIRI (arama ve OTP uçları) ───────────────────────────────
builder.Services.AddServiceDeskRateLimiting(builder.Configuration);
// ───── OTURUM (SESSION) ──────────────────────────────────────────────────
// Süreler ve OTP sınırları appsettings.json → "Auth" bölümünden gelir
var authSection = builder.Configuration.GetSection(AuthSettings.Section);
builder.Services.Configure<AuthSettings>(authSection);
var auth = authSection.Get<AuthSettings>() ?? new AuthSettings();

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(opt =>
{
    opt.IdleTimeout = TimeSpan.FromMinutes(auth.IdleTimeoutMinutes);
    opt.Cookie.Name = AuthSettings.CookieName;
    opt.Cookie.HttpOnly = true;                       // JavaScript okuyamaz
    opt.Cookie.IsEssential = true;
    opt.Cookie.SameSite = SameSiteMode.Lax;           // başka sitelerden gelen POST'larda gönderilmez
    opt.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest            // yerelde http ile de çalışsın
        : CookieSecurePolicy.Always;                  // canlıda yalnızca https
});

var app = builder.Build();

// ───── CANLI ORTAM ÖN KONTROLÜ ───────────────────────────────────────────
// Bağlantı dizesi yoksa / LocalDB ise uygulama açılmaz; diğer eksikler
// (AllowedHosts "*", e-posta Logging modunda …) günlüğe uyarı olarak yazılır.
if (app.Environment.IsProduction())
    ProductionReadiness.Enforce(app.Configuration, app.Logger);

// ───── GELİŞTİRME KOLAYLIĞI ───────────────────────────────────────────────
// Panel ve raporların dolu görünmesi için örnek veri üretir. Yalnızca
// Development'ta ve veritabanı boşsa çalışır. Canlıya çıkmadan önce bu blok
// ve Data/DevDataSeeder.cs silinecek.
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DevDataSeeder");
    try
    {
        // Hedef talep sayısı: appsettings.Development.json → DevData:SeedTicketCount
        // ya da ortam değişkeni DevData__SeedTicketCount. 0 / verilmemiş ise
        // varsayılan hacim (konu listesi kadar talep) üretilir.
        var hedefTalep = app.Configuration.GetValue<int>("DevData:SeedTicketCount");
        await DevDataSeeder.SeedAsync(db, logger, hedefTalep);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Örnek veri üretilemedi");
    }
}
else if (seedOnly)
{
    // Yanlışlıkla canlı/başka bir ortamda çalıştırılmasın
    app.Logger.LogError(
        "--seed yalnızca Development ortamında çalışır. Şu anki ortam: {Ortam}", app.Environment.EnvironmentName);
    return 1;
}

// Yalnızca örnek veri istenmişti: web sunucusunu hiç başlatmadan çık
if (seedOnly) return 0;

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Gövdesiz hata yanıtları (404, 403, 413 …) da aynı Türkçe hata sayfasına
// düşer: NotFound() dönen bir action artık tarayıcının boş "404" ekranını
// değil, ne olduğunu anlatan ve kullanıcıyı kendi alanına geri gönderen
// sayfayı gösterir. Durum kodu korunur.
app.UseStatusCodePagesWithReExecute("/Home/Error", "?code={0}");

// Güvenlik başlıkları: Content-Security-Policy (istek başına nonce),
// X-Content-Type-Options: nosniff, X-Frame-Options: DENY, Referrer-Policy,
// Permissions-Policy. Ayrıntı: Services/SecurityHeaders.cs
app.UseSecurityHeaders();

app.UseHttpsRedirection();
// Her isteğin kültürü de tr-TR: iş parçacığı havuzundan gelen istek
// sunucunun kültürüne düşmesin (RequestLocalization sabit tek kültürle)
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(trTR),
    SupportedCultures = new[] { trTR },
    SupportedUICultures = new[] { trTR }
});

app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseRateLimiter();   // session'dan sonra: bölüm anahtarı kullanıcı / bekleyen girişten üretilir
app.UseAuthorization();

// Kurulum / izleme: veritabanı bağlantısı + bekleyen migration (bkz. HealthEndpoint.cs)
app.MapServiceDeskHealth();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
return 0;

// Entegrasyon testleri (WebApplicationFactory<Program>) uygulamayı bu sınıf
// üzerinden ayağa kaldırır; üst düzey ifadelerin ürettiği sınıf varsayılan
// olarak internal olduğu için public yapılıyor.
public partial class Program { }
