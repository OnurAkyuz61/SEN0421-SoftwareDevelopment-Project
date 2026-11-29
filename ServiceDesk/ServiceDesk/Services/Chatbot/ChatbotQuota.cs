using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ServiceDesk.Services.Chatbot;

// Kullanıcı başına GÜNLÜK mesaj ve token sınırı (maliyet koruması).
//
// Kısa süreli yoğunluğu RateLimiting'deki "chatbot" politikası keser
// (dakikada N istek); bu sınıf gün boyu toplam kullanımı sayar.
// Sayaç sunucu belleğinde tutulur (IMemoryCache) ve yerel gün değişince
// sıfırlanır. Uygulama yeniden başlarsa da sıfırlanır: tek sunuculu ders
// projesi için yeterli, birden çok sunucuda dağıtık önbellek gerekir.
public class ChatbotQuota
{
    public sealed class Usage
    {
        public int Messages { get; set; }
        public int Tokens { get; set; }
    }

    private readonly IMemoryCache _cache;
    private readonly ChatbotSettings _cfg;

    public ChatbotQuota(IMemoryCache cache, IOptions<ChatbotSettings> cfg)
    {
        _cache = cache;
        _cfg = cfg.Value;
    }

    // Sınır aşıldıysa kullanıcıya gösterilecek mesaj, aşılmadıysa null (0 = sınırsız)
    public static string? LimitError(Usage usage, int messageLimit, int tokenLimit)
    {
        if (messageLimit > 0 && usage.Messages >= messageLimit)
            return $"Günlük chatbot mesaj sınırına ulaştınız ({messageLimit} mesaj). Yarın tekrar deneyebilir ya da destek talebi açabilirsiniz.";

        if (tokenLimit > 0 && usage.Tokens >= tokenLimit)
            return "Günlük chatbot kullanım sınırına ulaştınız. Yarın tekrar deneyebilir ya da destek talebi açabilirsiniz.";

        return null;
    }

    public string? Check(int userId) =>
        LimitError(Today(userId), _cfg.DailyMessageLimit, _cfg.DailyTokenLimit);

    public void Record(int userId, int tokens)
    {
        var usage = Today(userId);
        lock (usage)
        {
            usage.Messages++;
            usage.Tokens += Math.Max(0, tokens);
        }
    }

    public Usage Today(int userId)
    {
        var bugun = AppTime.LocalToday;
        return _cache.GetOrCreate($"chatbot-quota:{userId}:{bugun:yyyyMMdd}", e =>
        {
            // Gün bitince kayıt kendiliğinden düşer
            e.AbsoluteExpiration = new DateTimeOffset(AppTime.ToUtc(bugun.AddDays(1)), TimeSpan.Zero);
            return new Usage();
        })!;
    }
}
