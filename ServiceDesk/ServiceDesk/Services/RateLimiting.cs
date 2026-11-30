using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ServiceDesk.Models;

namespace ServiceDesk.Services;

// Arama ve OTP uçlarına istek sınırı (ASP.NET Core yerleşik rate limiter).
// Değerler appsettings.json → "RateLimiting" bölümünden okunur.
//
//   • otp    : OTP kanal seçimi / tekrar gönder / kod doğrulama.
//              İstemci IP'si + bekleyen giriş (session) başına sabit pencere.
//              Kod tahmini ve SMS bombardımanına karşı; hesap bazlı kilit
//              (LoginAuditService) bunun üzerine ikinci katmandır.
//   • search : talep, arşiv, bilgi bankası, kullanıcı ve onay aramaları.
//              Oturumdaki kullanıcı (yoksa IP) başına kayan pencere.
//   • chatbot: Destek Asistanı mesajları (yapay zekâ maliyeti). Kullanıcı
//              başına kayan pencere; günlük toplam sınır ayrıca ChatbotQuota'da.
public static class RateLimitPolicies
{
    public const string Otp = "otp";
    public const string Search = "search";
    public const string Chatbot = "chatbot";
}

public class RateLimitSettings
{
    public const string Section = "RateLimiting";

    public bool Enabled { get; set; } = true;

    public int OtpPermitLimit { get; set; } = 10;
    public int OtpWindowSeconds { get; set; } = 300;

    public int SearchPermitLimit { get; set; } = 60;
    public int SearchWindowSeconds { get; set; } = 60;
    public int SearchSegments { get; set; } = 6;

    public int ChatbotPermitLimit { get; set; } = 10;
    public int ChatbotWindowSeconds { get; set; } = 60;
}

public static class RateLimitingSetup
{
    public static IServiceCollection AddServiceDeskRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var cfg = config.GetSection(RateLimitSettings.Section).Get<RateLimitSettings>() ?? new RateLimitSettings();

        services.AddRateLimiter(opt =>
        {
            opt.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            opt.AddPolicy(RateLimitPolicies.Otp, ctx =>
            {
                if (!cfg.Enabled) return RateLimitPartition.GetNoLimiter("off");

                // IP + bekleyen kullanıcı: aynı NAT arkasındaki farklı kullanıcılar
                // birbirini kilitlemez, aynı kişinin farklı IP'leri de ayrı sayılır
                var pending = TryGetSessionInt(ctx, SessionKeys.PendingUserId);
                var key = $"otp:{ctx.Connection.RemoteIpAddress}:{pending}";

                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = cfg.OtpPermitLimit,
                    Window = TimeSpan.FromSeconds(cfg.OtpWindowSeconds),
                    QueueLimit = 0
                });
            });

            opt.AddPolicy(RateLimitPolicies.Search, ctx =>
            {
                if (!cfg.Enabled) return RateLimitPartition.GetNoLimiter("off");

                var user = TryGetSessionInt(ctx, SessionKeys.UserId);
                var key = user != null ? $"search:u{user}" : $"search:ip{ctx.Connection.RemoteIpAddress}";

                return RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = cfg.SearchPermitLimit,
                    Window = TimeSpan.FromSeconds(cfg.SearchWindowSeconds),
                    SegmentsPerWindow = Math.Max(1, cfg.SearchSegments),
                    QueueLimit = 0
                });
            });

            opt.AddPolicy(RateLimitPolicies.Chatbot, ctx =>
            {
                if (!cfg.Enabled) return RateLimitPartition.GetNoLimiter("off");

                var user = TryGetSessionInt(ctx, SessionKeys.UserId);
                var key = user != null ? $"chatbot:u{user}" : $"chatbot:ip{ctx.Connection.RemoteIpAddress}";

                return RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = cfg.ChatbotPermitLimit,
                    Window = TimeSpan.FromSeconds(cfg.ChatbotWindowSeconds),
                    SegmentsPerWindow = 6,
                    QueueLimit = 0
                });
            });

            // Reddedilen istek: Retry-After başlığı + denetim kaydı + Türkçe hata sayfası
            opt.OnRejected = async (context, token) =>
            {
                var http = context.HttpContext;

                // Retry-After her zaman yazılır: yerleşik sabit / kayan
                // pencere sınırlayıcıları kuyruk kapalıyken (QueueLimit = 0)
                // RetryAfter bilgisi ÜRETMEDİĞİ için eskiden başlık hiç
                // gönderilmiyordu ve istemci ne kadar bekleyeceğini
                // bilmiyordu (öneri ucu her tuşta yeniden deniyordu).
                http.Response.Headers.RetryAfter =
                    RetryAfterSeconds(context, cfg).ToString(CultureInfo.InvariantCulture);

                try
                {
                    var audit = http.RequestServices.GetRequiredService<AuditService>();
                    var userId = TryGetSessionInt(http, SessionKeys.UserId) ?? TryGetSessionInt(http, SessionKeys.PendingUserId);
                    await audit.WriteAsync(AuditAction.RateLimited, userId, detail: $"{http.Request.Method} {http.Request.Path}");
                }
                catch
                {
                    // Denetim kaydı yazılamasa da 429 yanıtı dönmeli
                }

                // JSON uçları (api/...) Accept başlığı gelmese de JSON yanıt
                // almalı: sözleşmesi { error: "..." } olan bir uçtan HTML
                // sayfası dönerse istemci onu ayrıştıramaz ("Unexpected
                // token <") ve kullanıcıya hiçbir açıklama ulaşmaz.
                var wantsJson = http.Request.Headers.Accept.ToString().Contains("application/json")
                    || http.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase);

                if (wantsJson)
                {
                    await http.Response.WriteAsJsonAsync(new { error = "Çok fazla istek. Lütfen biraz bekleyin." }, token);
                }
                else
                {
                    http.Response.ContentType = "text/html; charset=utf-8";
                    await http.Response.WriteAsync(
                        "<!doctype html><meta charset=utf-8><title>Çok fazla istek</title>" +
                        "<div style=\"font-family:sans-serif;max-width:480px;margin:80px auto;text-align:center\">" +
                        "<h2>Çok fazla istek gönderildi</h2><p>Kısa sürede çok sayıda istek alındı. " +
                        "Lütfen biraz bekleyip yeniden deneyin.</p><p><a href=\"javascript:history.back()\">Geri dön</a></p></div>",
                        token);
                }
            };
        });

        return services;
    }

    // İstemcinin ne kadar bekleyeceği. Sınırlayıcı bir süre bildirdiyse o,
    // bildirmediyse reddeden politikanın PENCERE süresi: istemci en kötü
    // durumda bu kadar bekler. Politika, isteği karşılayan uç noktanın
    // [EnableRateLimiting] bilgisinden okunur.
    private static int RetryAfterSeconds(OnRejectedContext context, RateLimitSettings cfg)
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) && retry.TotalSeconds >= 1)
            return (int)Math.Ceiling(retry.TotalSeconds);

        var policy = context.HttpContext.GetEndpoint()?.Metadata
            .GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

        return policy switch
        {
            RateLimitPolicies.Otp => Math.Max(1, cfg.OtpWindowSeconds),
            RateLimitPolicies.Chatbot => Math.Max(1, cfg.ChatbotWindowSeconds),
            _ => Math.Max(1, cfg.SearchWindowSeconds)
        };
    }

    private static int? TryGetSessionInt(HttpContext ctx, string key)
    {
        try { return ctx.Session.IsAvailable ? ctx.Session.GetInt32(key) : null; }
        catch (InvalidOperationException) { return null; }
    }
}
