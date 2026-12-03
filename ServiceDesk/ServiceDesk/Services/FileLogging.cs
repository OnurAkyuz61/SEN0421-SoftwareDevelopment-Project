using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace ServiceDesk.Services;

// ───── UYGULAMA GÜNLÜĞÜNÜ DOSYAYA YAZMA ─────────────────────────────────────
//
// Konsol günlüğü pencere kapanınca kaybolur. Bu sağlayıcı her satırı
// günlük dosyaya yazar:  Logs/servicedesk-20261203.log
//
// Her satırda İZLEME KODU bulunur. Hata sayfası kullanıcıya "Takip numarası"
// olarak Activity.Current.Id'yi (yoksa HttpContext.TraceIdentifier'ı)
// gösterir; ikisi de bu satırlara yazılır:
//     2026-12-03 16:45:12.345 +03:00 [ERR] Microsoft.AspNetCore.Diagnostics...
//         trace=00-4bf9...-01 req=0HN8...:00000003
//         An unhandled exception has occurred while executing the request.
//         System.InvalidOperationException: ...
// Destek ekibi kullanıcının verdiği numarayı dosyada aratarak hatanın tam
// kaydını (istisna + yığın izi) bulur.
//
// Ayarlar appsettings.json → "FileLogging". Harici paket gerektirmez.
public class FileLoggingSettings
{
    public const string Section = "FileLogging";

    public bool Enabled { get; set; } = true;

    // Göreli yol: uygulama klasörüne göre (ContentRoot)
    public string Path { get; set; } = "Logs";

    public LogLevel MinLevel { get; set; } = LogLevel.Information;

    // Bu kadar günden eski dosyalar uygulama açılışında silinir (0 = silme)
    public int RetainDays { get; set; } = 14;
}

[ProviderAlias("File")]
public sealed class FileLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private readonly string _dir;
    private readonly LogLevel _min;
    private readonly object _lock = new();
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    // Klasör oluşturulamazsa (ör. sunucuda yazma izni yok) uygulama yine açılır;
    // yalnızca dosya günlüğü devre dışı kalır, konsol günlüğü çalışmaya devam eder.
    private readonly bool _disabled;

    public FileLoggerProvider(string directory, LogLevel minLevel, int retainDays)
    {
        _dir = directory;
        _min = minLevel;
        try
        {
            Directory.CreateDirectory(_dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _disabled = true;
            Console.Error.WriteLine($"Günlük klasörü oluşturulamadı ({_dir}): {ex.Message}. Dosya günlüğü kapalı.");
            return;
        }
        if (retainDays > 0) CleanOld(retainDays);
    }

    public string CurrentFile => System.IO.Path.Combine(_dir, $"servicedesk-{DateTime.Now:yyyyMMdd}.log");

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, c => new FileLogger(c, this));

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose() => _loggers.Clear();

    private void CleanOld(int retainDays)
    {
        try
        {
            var limit = DateTime.Now.AddDays(-retainDays);
            foreach (var f in Directory.EnumerateFiles(_dir, "servicedesk-*.log"))
                if (File.GetLastWriteTime(f) < limit) File.Delete(f);
        }
        catch (IOException) { /* temizlik başarısızsa uygulama yine açılır */ }
        catch (UnauthorizedAccessException) { }
    }

    internal bool IsEnabled(LogLevel level) => !_disabled && level != LogLevel.None && level >= _min;

    internal void Write(string category, LogLevel level, string message, Exception? ex)
    {
        // Hosting'in açtığı istek kapsamından istek kimliği (TraceIdentifier)
        string? requestId = null;
        _scopes.ForEachScope((scope, _) =>
        {
            if (scope is IEnumerable<KeyValuePair<string, object?>> props)
                foreach (var p in props)
                    if (p.Key == "RequestId" && p.Value is string s) requestId = s;
        }, (object?)null);

        var sb = new StringBuilder(256);
        sb.Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture));
        sb.Append(" [").Append(Short(level)).Append("] ").Append(category);
        sb.AppendLine();
        sb.Append("    trace=").Append(Activity.Current?.Id ?? "-")
          .Append(" req=").Append(requestId ?? "-");
        sb.AppendLine();
        sb.Append("    ").AppendLine(message.Replace("\n", "\n    "));
        if (ex != null) sb.Append("    ").AppendLine(ex.ToString().Replace("\n", "\n    "));

        lock (_lock)
        {
            try { File.AppendAllText(CurrentFile, sb.ToString(), Encoding.UTF8); }
            catch (IOException) { /* disk dolu / dosya kilitli: günlük kaybı uygulamayı durdurmaz */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string Short(LogLevel l) => l switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "---"
    };

    private sealed class FileLogger : ILogger
    {
        private readonly string _category;
        private readonly FileLoggerProvider _owner;

        public FileLogger(string category, FileLoggerProvider owner)
        {
            _category = category;
            _owner = owner;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull =>
            _owner._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => _owner.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                                Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            _owner.Write(_category, logLevel, formatter(state, exception), exception);
        }
    }
}

public static class FileLoggingExtensions
{
    // Program.cs: builder.AddServiceDeskFileLogging();
    public static WebApplicationBuilder AddServiceDeskFileLogging(this WebApplicationBuilder builder)
    {
        var cfg = builder.Configuration.GetSection(FileLoggingSettings.Section).Get<FileLoggingSettings>()
                  ?? new FileLoggingSettings();
        if (!cfg.Enabled) return builder;

        var dir = System.IO.Path.IsPathRooted(cfg.Path)
            ? cfg.Path
            : System.IO.Path.Combine(builder.Environment.ContentRootPath, cfg.Path);

        builder.Logging.AddProvider(new FileLoggerProvider(dir, cfg.MinLevel, cfg.RetainDays));
        return builder;
    }
}
