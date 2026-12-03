using System.Data.Common;
using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services.Messaging;

namespace ServiceDesk.Tests.Integration;

// ───── PERFORMANS ÖLÇÜM ALTYAPISI (SDS-354) ──────────────────────────────────
//
// Liste ekranlarının sayfa başına kaç SQL komutu çalıştırdığını ve ne kadar
// sürdüğünü ölçer. Normal test koşusunda ÇALIŞMAZ: SQL Server LocalDB ve
// 1000+ taleplik bir veritabanı gerektirdiği için ekip arkadaşlarının
// makinesinde ya da CI'da kırılmasın.
//
// Çalıştırmak için:
//   SERVICEDESK_PERF=1 dotnet test --filter ListPerformanceTests
// İsteğe bağlı:
//   SERVICEDESK_PERF_TICKETS=1000   (üretilecek talep sayısı, varsayılan 1000)
//   SERVICEDESK_PERF_DB=ServiceDeskPerfTest   (veritabanı adı)
//
// Ölçüm AYRI bir veritabanında yapılır (varsayılan: ServiceDeskPerfTest);
// geliştirme veritabanı ServiceDeskDb'ye dokunulmaz.

// Ortam değişkeni verilmediyse testi "atlandı" olarak işaretler.
public sealed class PerfFactAttribute : FactAttribute
{
    public PerfFactAttribute()
    {
        if (!PerfSettings.Enabled)
            Skip = "Performans ölçümü kapalı. Açmak için: SERVICEDESK_PERF=1";
    }
}

public static class PerfSettings
{
    public static bool Enabled =>
        Environment.GetEnvironmentVariable("SERVICEDESK_PERF") == "1";

    public static int TicketCount =>
        int.TryParse(Environment.GetEnvironmentVariable("SERVICEDESK_PERF_TICKETS"), out var n) && n > 0
            ? n : 1000;

    public static string DatabaseName =>
        Environment.GetEnvironmentVariable("SERVICEDESK_PERF_DB") is { Length: > 0 } ad
            ? ad : "ServiceDeskPerfTest";

    public static string ConnectionString =>
        $@"Server=(localdb)\MSSQLLocalDB;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True";
}

// Çalışan SQL komutlarını sayar. Sayaç istek öncesi sıfırlanır, istek
// bitince okunur (arka plan servisleri kapalı olduğu için araya başka
// komut girmez).
public sealed class SqlCommandCounter : DbCommandInterceptor
{
    private int _count;
    private readonly List<string> _commands = new();
    private bool _collect;

    public int Count => Volatile.Read(ref _count);
    public IReadOnlyList<string> Commands => _commands;

    public void Reset(bool collectText = false)
    {
        Volatile.Write(ref _count, 0);
        lock (_commands) _commands.Clear();
        _collect = collectText;
    }

    private void Say(DbCommand command)
    {
        Interlocked.Increment(ref _count);
        if (!_collect) return;
        lock (_commands) _commands.Add(command.CommandText);
    }

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData e, DbDataReader result)
    {
        Say(command);
        return base.ReaderExecuted(command, e, result);
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData e, DbDataReader result, CancellationToken token = default)
    {
        Say(command);
        return base.ReaderExecutedAsync(command, e, result, token);
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData e, object? result)
    {
        Say(command);
        return base.ScalarExecuted(command, e, result);
    }

    public override ValueTask<object?> ScalarExecutedAsync(
        DbCommand command, CommandExecutedEventData e, object? result, CancellationToken token = default)
    {
        Say(command);
        return base.ScalarExecutedAsync(command, e, result, token);
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData e, int result)
    {
        Say(command);
        return base.NonQueryExecuted(command, e, result);
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command, CommandExecutedEventData e, int result, CancellationToken token = default)
    {
        Say(command);
        return base.NonQueryExecutedAsync(command, e, result, token);
    }
}

// Uygulamayı gerçek Program.cs ile ama SQL Server LocalDB üzerindeki ayrı bir
// ölçüm veritabanına bağlayarak ayağa kaldırır ve DevDataSeeder ile 1000+
// talep üretir.
public class PerfFactory : WebApplicationFactory<Program>
{
    // DevDataSeeder'ın oluşturduğu demo hesaplar
    public static readonly TestAccount Admin = new("admin@servicedesk.local", "05321234567", UserRole.Admin);
    public static readonly TestAccount User = new("user@servicedesk.local", "05321112233", UserRole.User);
    public const string AdminPassword = "admin123";
    public const string UserPassword = "user123";

    public SqlCommandCounter Counter { get; } = new();
    public FakeSmsSender Sms { get; } = new();
    public int SeededTickets { get; private set; }

    static PerfFactory()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable("RateLimiting__Enabled", "false");
        Environment.SetEnvironmentVariable("Chatbot__Provider", "Logging");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            // EF Core 9+: AddDbContext yapılandırması (Program.cs'teki UseSqlServer)
            // ayrı bir IDbContextOptionsConfiguration olarak da kayıtlı; o da
            // silinmezse iki sağlayıcı birden kayıtlı kalır ve DbContext açılmaz.
            services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o
                .UseSqlServer(PerfSettings.ConnectionString)
                .AddInterceptors(Counter));

            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);

            // Arka plan servisleri kapalı: ölçümün ortasında sorgu çalıştırmasınlar
            var jobs = services
                .Where(d => d.ServiceType == typeof(IHostedService)
                            && d.ImplementationType?.Assembly == typeof(Program).Assembly)
                .ToList();
            foreach (var job in jobs) services.Remove(job);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Perf");

        // Şema + seed veri (HasData: SLA politikaları, kategoriler, anket şablonu)
        db.Database.EnsureCreated();
        DevDataSeeder.SeedAsync(db, logger, PerfSettings.TicketCount).GetAwaiter().GetResult();
        SeededTickets = db.Tickets.IgnoreQueryFilters().Count();

        return host;
    }

    public HttpClient CreateBrowserClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri("https://localhost")
    });

    public T Query<T>(Func<AppDbContext, T> query)
    {
        using var scope = Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}

// Tek sayfanın ölçüm sonucu
public sealed record SayfaOlcum(string Ekran, string Url, int Sorgu, double Ms)
{
    public override string ToString() => $"{Ekran,-28} {Url,-46} {Sorgu,4} sorgu  {Ms,8:0.0} ms";
}

public static class PerfOlcer
{
    // Sayfayı ısıtır, sonra tekrar tekrar ölçer ve ortanca süreyi döner.
    // Sorgu adedi her koşuda aynı olmalı; değişirse (önbellek vb.) en
    // büyüğü raporlanır.
    public static async Task<SayfaOlcum> OlcAsync(
        PerfFactory factory, TestBrowser browser, string ekran, string url, int tekrar = 5)
    {
        // Isınma: ilk istek derleme / sorgu planı maliyetini taşır
        var ilk = await browser.Client.GetAsync(url);
        if (!ilk.IsSuccessStatusCode)
            throw new InvalidOperationException($"{ekran} ({url}) açılamadı: {(int)ilk.StatusCode}");

        var sureler = new List<double>();
        var enCokSorgu = 0;

        for (var i = 0; i < tekrar; i++)
        {
            factory.Counter.Reset();
            var saat = Stopwatch.StartNew();
            var res = await browser.Client.GetAsync(url);
            await res.Content.ReadAsByteArrayAsync();   // gövde tamamen okunsun
            saat.Stop();

            sureler.Add(saat.Elapsed.TotalMilliseconds);
            enCokSorgu = Math.Max(enCokSorgu, factory.Counter.Count);
        }

        sureler.Sort();
        return new SayfaOlcum(ekran, url, enCokSorgu, sureler[sureler.Count / 2]);
    }
}
