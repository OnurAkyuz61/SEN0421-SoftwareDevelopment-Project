namespace ServiceDesk.Services.Chatbot;

// Chatbot ayarları: appsettings.json → "Chatbot".
//
//   Provider : None    → yapay zekâ kapalı, yalnızca anahtar kelime araması (SearchService)
//              Logging → geliştirme sağlayıcısı: dış servise gitmez, isteği loglar ve
//                        bağlamdaki makalelerden basit bir cevap üretir (varsayılan)
//              OpenAI  → OpenAI uyumlu /chat/completions ucu (OpenAI, Groq, Ollama ...)
//
// API anahtarı appsettings.json'a YAZILMAZ. Okunduğu yerler:
//   • Geliştirme: dotnet user-secrets set "Chatbot:ApiKey" "sk-..."
//   • Sunucu    : ortam değişkeni Chatbot__ApiKey
public class ChatbotSettings
{
    public const string Section = "Chatbot";

    public string Provider { get; set; } = "Logging";

    public string ApiUrl { get; set; } = "https://api.openai.com/v1/chat/completions";
    public string Model { get; set; } = "gpt-4o-mini";
    public string? ApiKey { get; set; }

    // Bu süre içinde cevap gelmezse anahtar kelime aramasına geri düşülür
    public int TimeoutSeconds { get; set; } = 15;

    // RAG: modele bağlam olarak verilecek en fazla makale (3–5 arası tutulur)
    public int MaxContextArticles { get; set; } = 4;

    // Oturumda saklanan son mesaj sayısı (soru + cevap ayrı sayılır)
    public int MaxHistoryMessages { get; set; } = 6;

    // Tek cevabın en fazla token'ı (maliyet koruması)
    public int MaxAnswerTokens { get; set; } = 400;

    // Kullanıcı başına günlük sınırlar (0 = sınırsız)
    public int DailyMessageLimit { get; set; } = 50;
    public int DailyTokenLimit { get; set; } = 20000;

    public bool AiEnabled => !string.Equals(Provider, "None", StringComparison.OrdinalIgnoreCase);

    public int ContextArticleCount => Math.Clamp(MaxContextArticles, 3, 5);
}
