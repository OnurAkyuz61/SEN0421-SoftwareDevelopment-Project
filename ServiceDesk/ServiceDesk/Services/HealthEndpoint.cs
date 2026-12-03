using System.Reflection;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;

namespace ServiceDesk.Services;

// ───── /health — KURULUM VE ÇALIŞMA DOĞRULAMASI ─────────────────────────────
//
// Kurulumdan sonra (ya da sunucuda) uygulamanın gerçekten ayakta olduğunu tek
// adreste gösterir:
//   • Veritabanına bağlanılabiliyor mu?
//   • Uygulanmamış (bekleyen) migration var mı?
//
// Yanıt JSON'dur; durum kodu:
//   200 Healthy  : bağlantı var, bekleyen migration yok
//   200 Degraded : bağlantı var ama bekleyen migration var
//                  ("dotnet ef database update" çalıştırılmalı)
//   503 Unhealthy: veritabanına bağlanılamıyor
//
// Giriş gerektirmez (kurulum script'i ve izleme aracı oturum açamaz). Bu
// yüzden yalnızca durum bilgisi döner: bağlantı dizesi, sunucu adı, hata
// ayrıntısı gibi bilgiler YAZILMAZ — hata ayrıntısı uygulama günlüğündedir.
//
// Not: Entegrasyon testlerinde veritabanı EnsureCreated ile kurulduğu için
// migration geçmişi tablosu yoktur; orada "pending" sayısı bütün migration'lar
// olur. Ortam "Testing" ise migration kontrolü atlanır.
public static class HealthEndpoint
{
    public sealed record MigrationInfo(bool Checked, int Applied, int Pending, IReadOnlyList<string> PendingNames);

    public sealed record Report(string Status, string Environment, string Version, DateTime TimeUtc,
                                bool DatabaseConnected, MigrationInfo Migrations);

    // Saf karar: birim testi yazılabilir
    public static string Decide(bool canConnect, int pendingMigrations) =>
        !canConnect ? "Unhealthy" : pendingMigrations > 0 ? "Degraded" : "Healthy";

    public static IEndpointRouteBuilder MapServiceDeskHealth(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", async (AppDbContext db, IWebHostEnvironment env,
                                     ILoggerFactory logs, HttpContext http, CancellationToken token) =>
        {
            var log = logs.CreateLogger("Health");
            http.Response.Headers["Cache-Control"] = "no-store";

            bool canConnect;
            try
            {
                canConnect = await db.Database.CanConnectAsync(token);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Sağlık kontrolü: veritabanına bağlanılamadı");
                canConnect = false;
            }

            var migrations = new MigrationInfo(false, 0, 0, Array.Empty<string>());
            if (canConnect && !env.IsEnvironment("Testing") && db.Database.IsRelational())
            {
                try
                {
                    var applied = (await db.Database.GetAppliedMigrationsAsync(token)).Count();
                    var pending = (await db.Database.GetPendingMigrationsAsync(token)).ToList();
                    migrations = new MigrationInfo(true, applied, pending.Count, pending);
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "Sağlık kontrolü: migration durumu okunamadı");
                }
            }

            var status = Decide(canConnect, migrations.Pending);
            var version = typeof(HealthEndpoint).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";

            var report = new Report(status, env.EnvironmentName, version, AppTime.UtcNow, canConnect, migrations);
            return Results.Json(report, statusCode: canConnect
                ? StatusCodes.Status200OK
                : StatusCodes.Status503ServiceUnavailable);
        });

        return app;
    }
}
