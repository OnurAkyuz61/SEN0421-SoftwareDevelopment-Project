using System.Security.Cryptography;

namespace ServiceDesk.Services;

// ───── GÜVENLİK BAŞLIKLARI (OWASP A05 – Security Misconfiguration) ─────────
//
// Her yanıta eklenen başlıklar:
//   • Content-Security-Policy   : tarayıcı yalnızca bu siteden gelen ve
//                                 istek başına üretilen "nonce" taşıyan
//                                 betikleri çalıştırır. Bir XSS açığı olsa
//                                 bile saldırganın yazdığı <script> veya
//                                 onclick="..." çalışmaz.
//   • X-Content-Type-Options    : nosniff — içerik türü tahmin edilmez
//   • X-Frame-Options           : DENY — sayfa başka sitede çerçeveye
//                                 alınamaz (clickjacking)
//   • Referrer-Policy           : başka siteye giderken yalnızca alan adı
//                                 gönderilir; talep numarası / adres sızmaz
//   • Permissions-Policy        : kamera, mikrofon, konum vb. kapalı
//   • Cross-Origin-Opener-Policy: başka sitenin açtığı pencere bu sekmeye
//                                 erişemez
//
// Ayarlar appsettings.json → "SecurityHeaders". CSP'yi canlıda önce yalnızca
// raporlayarak denemek için "CspReportOnly": true yapılabilir.
//
// Satır içi betik yazan view'lar nonce'u şöyle alır:
//     <script nonce="@Context.CspNonce()"> ... </script>
// Satır içi olay öznitelikleri (onclick, onsubmit) CSP'de nonce ile de
// çalışmaz; onların yerine data-confirm / data-sd-action kullanılır
// (wwwroot/js/ui-actions.js).
public class SecurityHeadersSettings
{
    public const string Section = "SecurityHeaders";

    public bool Enabled { get; set; } = true;

    // true: CSP ihlali engellenmez, yalnızca tarayıcı konsoluna yazılır
    public bool CspReportOnly { get; set; } = false;

    // Google Fonts gibi dış stil / yazı tipi kaynakları
    public string[] ExtraStyleSources { get; set; } = { "https://fonts.googleapis.com" };
    public string[] ExtraFontSources { get; set; } = { "https://fonts.gstatic.com" };
}

public static class SecurityHeaders
{
    private const string NonceKey = "__sd_csp_nonce";

    // İstek başına bir kez üretilen nonce (128 bit). base64url (yalnızca harf,
    // rakam, - ve _): Razor özniteliğe yazarken "+" gibi karakterleri &#x2B;
    // olarak kodlamasın, HTML'deki değer başlıktakiyle birebir aynı kalsın.
    public static string CspNonce(this HttpContext context)
    {
        if (context.Items.TryGetValue(NonceKey, out var v) && v is string s) return s;

        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        context.Items[NonceKey] = nonce;
        return nonce;
    }

    // CSP metni. Saf fonksiyon: birim testi yazılabilir.
    //
    // style-src 'unsafe-inline': view'larda çok sayıda style="" özniteliği
    // ve Bootstrap'in JavaScript ile yazdığı satır içi stiller var. Stil
    // enjeksiyonu betik çalıştıramaz; risk düşük, kabul edildi.
    public static string BuildCsp(string nonce, SecurityHeadersSettings cfg, bool upgradeInsecure)
    {
        var parts = new List<string>
        {
            "default-src 'self'",
            $"script-src 'self' 'nonce-{nonce}'",
            "style-src " + string.Join(' ', new[] { "'self'", "'unsafe-inline'" }.Concat(cfg.ExtraStyleSources)),
            "font-src " + string.Join(' ', new[] { "'self'", "data:" }.Concat(cfg.ExtraFontSources)),
            // Ek dosya önizlemeleri (blob:), küçük görseller (data:)
            "img-src 'self' data: blob:",
            "connect-src 'self'",
            "media-src 'self' blob:",
            "object-src 'none'",
            "base-uri 'self'",
            "form-action 'self'",
            "frame-ancestors 'none'"
        };
        if (upgradeInsecure) parts.Add("upgrade-insecure-requests");
        return string.Join("; ", parts);
    }

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (ctx, next) =>
        {
            var cfg = ctx.RequestServices
                .GetRequiredService<Microsoft.Extensions.Options.IOptions<SecurityHeadersSettings>>().Value;
            var env = ctx.RequestServices.GetRequiredService<IWebHostEnvironment>();

            var h = ctx.Response.Headers;

            // Bu başlık her zaman vardı (Program.cs); ayar kapatılsa da kalır
            h["X-Content-Type-Options"] = "nosniff";

            if (cfg.Enabled)
            {
                var csp = BuildCsp(ctx.CspNonce(), cfg, upgradeInsecure: !env.IsDevelopment());
                h[cfg.CspReportOnly ? "Content-Security-Policy-Report-Only" : "Content-Security-Policy"] = csp;
                h["X-Frame-Options"] = "DENY";
                h["Referrer-Policy"] = "strict-origin-when-cross-origin";
                h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
                h["Cross-Origin-Opener-Policy"] = "same-origin";
            }

            // Ek dosya indirme / önizleme yanıtları (FileServing) kendi daha
            // sıkı CSP'sini (sandbox) yazar; o başlık bunu ezer.
            await next();
        });
    }
}
