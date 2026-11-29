using System.Text.Json;
using System.Text.RegularExpressions;

namespace ServiceDesk.Services.Chatbot;

// GELİŞTİRME SAĞLAYICISI (Chatbot:Provider = Logging, varsayılan).
//
// Dış servise istek atmaz, API anahtarı gerektirmez. İsteği loglar ve
// prompt'taki bağlamdan basit, öngörülebilir bir cevap üretir. Böylece
// arayüz, RAG bağlamı, sohbet geçmişi, limit ve log akışı anahtarsız
// denenebilir. Token sayısı yaklaşık hesaplanır (4 karakter ≈ 1 token).
public class LoggingChatClient : IChatCompletionClient
{
    private static readonly Regex ArticleTitle =
        new("<makale id=\"\\d+\" baslik=\"([^\"]*)\">", RegexOptions.Compiled);

    private static readonly Regex TicketTag =
        new("<talep no=\"([^\"]*)\" durum=\"([^\"]*)\" sla=\"([^\"]*)\">([^<]*)</talep>", RegexOptions.Compiled);

    private readonly ILogger<LoggingChatClient> _log;

    public LoggingChatClient(ILogger<LoggingChatClient> log) => _log = log;

    public string Name => "Logging";

    public Task<ChatCompletionResult> CompleteAsync(ChatRequest request, CancellationToken token)
    {
        var last = request.Messages.LastOrDefault(m => m.Role == "user")?.Content ?? "";

        var text = request.JsonMode ? SuggestionJson(last)
                 : last.Contains("<talepler>") ? StatusText(last)
                 : AnswerText(last);

        var promptTokens = request.Messages.Sum(m => m.Content.Length) / 4;
        var completionTokens = text.Length / 4;

        _log.LogInformation("[Chatbot/Logging] {Count} mesaj, yaklaşık {Tokens} token (dış servise gönderilmedi).",
            request.Messages.Count, promptTokens);

        return Task.FromResult(new ChatCompletionResult(text, promptTokens, completionTokens));
    }

    private static string AnswerText(string prompt)
    {
        var basliklar = ArticleTitle.Matches(prompt).Select(m => m.Groups[1].Value).ToList();
        if (basliklar.Count == 0)
            return "Bu konuda bilgi bankasında bilgi bulamadım. İsterseniz destek talebi açabilirsiniz.";

        return "Sorunuzla ilgili bilgi bankasında şu makaleler var: " + string.Join(", ", basliklar) +
               ". Adımlar için makaleyi açabilirsiniz; sorun devam ederse talep oluşturun." +
               "\n(Geliştirme modu: gerçek yapay zekâ kapalı.)";
    }

    private static string StatusText(string prompt)
    {
        var satirlar = TicketTag.Matches(prompt)
            .Select(m => $"• {m.Groups[1].Value} {m.Groups[4].Value} — {m.Groups[2].Value} (SLA: {m.Groups[3].Value})")
            .ToList();

        return satirlar.Count == 0 ? "Henüz açtığınız bir talep yok." : "Talepleriniz:\n" + string.Join("\n", satirlar);
    }

    // Konuşmadaki ilk kullanıcı cümlesi başlık, tüm kullanıcı cümleleri açıklama olur
    private static string SuggestionJson(string prompt)
    {
        const string onEk = "Kullanıcı: ";
        var kullanici = prompt.Split('\n')
            .Where(l => l.StartsWith(onEk, StringComparison.Ordinal))
            .Select(l => l[onEk.Length..].Trim())
            .ToList();

        return JsonSerializer.Serialize(new
        {
            title = ChatbotPrompt.Cut(kullanici.FirstOrDefault() ?? "Destek talebi", ChatbotPrompt.MaxTitleLength),
            description = string.Join("\n", kullanici),
            category = ""
        });
    }
}
