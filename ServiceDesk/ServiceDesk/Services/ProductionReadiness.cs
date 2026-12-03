namespace ServiceDesk.Services;

// ───── CANLIYA ÇIKIŞ ÖN KONTROLÜ ────────────────────────────────────────────
//
// Uygulama Production ortamında açılırken yapılandırmayı kontrol eder.
// Ciddi eksiklikte (bağlantı dizesi yok / LocalDB) uygulama HİÇ AÇILMAZ:
// yarım yapılandırmayla açılıp kullanıcı verisini yanlış yere yazmasındansa
// başlarken net bir hata vermesi daha güvenli. Diğer maddeler uyarı olarak
// günlüğe yazılır.
//
// Kontrol listesinin tamamı: docs/kilavuzlar/canliya-cikis-kontrol-listesi.md
//
// Saf sınıf: yapılandırma sözlüğü alır, bulgu listesi döner (birim testi).
public static class ProductionReadiness
{
    public enum Severity { Warning, Error }

    public sealed record Finding(Severity Level, string Key, string Message);

    public static IReadOnlyList<Finding> Check(IConfiguration cfg)
    {
        var list = new List<Finding>();

        var conn = cfg.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(conn))
            list.Add(new(Severity.Error, "ConnectionStrings:DefaultConnection",
                "Veritabanı bağlantı dizesi tanımlı değil. Ortam değişkeni ConnectionStrings__DefaultConnection ile verin."));
        else if (conn.Contains("(localdb)", StringComparison.OrdinalIgnoreCase))
            list.Add(new(Severity.Error, "ConnectionStrings:DefaultConnection",
                "Canlı ortamda LocalDB kullanılamaz (yalnızca geliştirici bilgisayarı içindir)."));

        var hosts = cfg["AllowedHosts"];
        if (string.IsNullOrWhiteSpace(hosts) || hosts.Trim() == "*")
            list.Add(new(Severity.Warning, "AllowedHosts",
                "AllowedHosts \"*\": her alan adından gelen istek kabul edilir. Sunucunun alan adını yazın."));

        if (!string.Equals(cfg["Messaging:Email:Mode"], "Smtp", StringComparison.OrdinalIgnoreCase))
            list.Add(new(Severity.Warning, "Messaging:Email:Mode",
                "E-posta Logging modunda: bildirimler gönderilmez, yalnızca günlüğe yazılır."));
        else if (string.IsNullOrWhiteSpace(cfg["Messaging:Email:Smtp:Host"]))
            list.Add(new(Severity.Warning, "Messaging:Email:Smtp:Host", "SMTP sunucusu tanımlı değil."));

        var baseUrl = cfg["Messaging:Email:PublicBaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl) || baseUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase))
            list.Add(new(Severity.Warning, "Messaging:Email:PublicBaseUrl",
                "E-postalardaki bağlantılar localhost'u gösteriyor; sunucunun gerçek adresini yazın."));
        else if (!baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            list.Add(new(Severity.Warning, "Messaging:Email:PublicBaseUrl",
                "E-postalardaki bağlantılar https ile başlamalı."));

        foreach (var key in new[] { "Messaging:Sms:Provider", "Messaging:WhatsApp:Provider", "Uploads:Scanner:Provider" })
            if (string.Equals(cfg[key], "Logging", StringComparison.OrdinalIgnoreCase))
                list.Add(new(Severity.Warning, key,
                    $"{key} = Logging (simülasyon). Gerçek sağlayıcı bağlanana kadar bu kanal gerçek gönderim yapmaz."));

        if (string.Equals(cfg["SecurityHeaders:Enabled"], "false", StringComparison.OrdinalIgnoreCase))
            list.Add(new(Severity.Warning, "SecurityHeaders:Enabled", "Güvenlik başlıkları (CSP vb.) kapalı."));

        return list;
    }

    // Program.cs: Production'da açılışta çağrılır
    public static void Enforce(IConfiguration cfg, ILogger log)
    {
        var findings = Check(cfg);
        foreach (var f in findings.Where(f => f.Level == Severity.Warning))
            log.LogWarning("Canlı ortam uyarısı [{Key}]: {Message}", f.Key, f.Message);

        var errors = findings.Where(f => f.Level == Severity.Error).ToList();
        if (errors.Count == 0) return;

        foreach (var e in errors)
            log.LogCritical("Canlı ortam HATASI [{Key}]: {Message}", e.Key, e.Message);

        throw new InvalidOperationException(
            "Canlı ortam yapılandırması eksik: " + string.Join(" | ", errors.Select(e => e.Message)));
    }
}
