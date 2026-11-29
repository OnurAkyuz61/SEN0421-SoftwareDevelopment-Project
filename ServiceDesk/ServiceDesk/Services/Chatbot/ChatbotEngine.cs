using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace ServiceDesk.Services.Chatbot;

public sealed record ChatbotReply(string Text, bool UsedAi, string? Info,
                                  int PromptTokens, int CompletionTokens, long ElapsedMs)
{
    public int TotalTokens => PromptTokens + CompletionTokens;
}

// YAPAY ZEKÂ CEVAP AKIŞI: prompt kurulur, sağlayıcı çağrılır, sağlayıcı hata
// verirse ya da zamanında cevap vermezse anahtar kelime sonucuna geri düşülür.
//
// Veritabanına dokunmaz: makaleleri ve talepleri çağıran (ChatbotController)
// verir. Bu sayede sahte LLM istemcisiyle birim testi yazılabiliyor.
public class ChatbotEngine
{
    public const string SearchFallbackInfo =
        "Yapay zekâ servisine şu an ulaşılamıyor; bilgi bankası arama sonuçları gösteriliyor.";

    public const string StatusFallbackInfo =
        "Yapay zekâ servisine şu an ulaşılamıyor; talepleriniz liste olarak gösteriliyor.";

    private readonly IChatCompletionClient _client;
    private readonly ChatbotSettings _cfg;
    private readonly ILogger<ChatbotEngine> _log;

    public ChatbotEngine(IChatCompletionClient client, IOptions<ChatbotSettings> cfg, ILogger<ChatbotEngine> log)
    {
        _client = client;
        _cfg = cfg.Value;
        _log = log;
    }

    public bool AiEnabled => _cfg.AiEnabled;

    // Bilgi bankası destekli cevap (RAG)
    public Task<ChatbotReply> AnswerAsync(string question, IReadOnlyList<ContextArticle> articles,
                                          IReadOnlyList<ChatMessage> history, CancellationToken token = default) =>
        RunAsync(ChatbotPrompt.ForAnswer(question, articles, history),
                 ChatbotPrompt.KeywordAnswer(articles), SearchFallbackInfo, token);

    // "Talebim ne durumda?" — yalnızca kullanıcının kendi talepleri
    public Task<ChatbotReply> TicketStatusAsync(string question, IReadOnlyList<TicketLine> tickets,
                                                IReadOnlyList<ChatMessage> history, CancellationToken token = default) =>
        RunAsync(ChatbotPrompt.ForTicketStatus(question, tickets, history),
                 ChatbotPrompt.TicketStatusText(tickets), StatusFallbackInfo, token);

    // Konuşmadan talep taslağı. Yapay zekâ yoksa / hata verirse basit taslak.
    public async Task<TicketSuggestion> SuggestTicketAsync(IReadOnlyList<ChatMessage> history,
                                                           IReadOnlyList<string> categories,
                                                           CancellationToken token = default)
    {
        var userMessages = history.Where(m => m.Role == "user").Select(m => m.Content).ToList();
        var yedek = ChatbotPrompt.HeuristicTicket(userMessages);
        if (!_cfg.AiEnabled || userMessages.Count == 0) return yedek;

        try
        {
            var r = await CallAsync(new ChatRequest(ChatbotPrompt.ForTicketSuggestion(history, categories),
                                                    _cfg.MaxAnswerTokens, JsonMode: true), token);
            var oneri = ChatbotPrompt.ParseTicketSuggestion(r.Text, categories) ?? yedek;
            return oneri with { Tokens = r.TotalTokens };
        }
        catch (Exception ex) when (IsServiceFailure(ex, token))
        {
            _log.LogWarning(ex, "Talep önerisi üretilemedi ({Provider}); konuşmadan basit taslak çıkarıldı.", _client.Name);
            return yedek;
        }
    }

    private async Task<ChatbotReply> RunAsync(List<ChatMessage> messages, string fallbackText,
                                              string fallbackInfo, CancellationToken token)
    {
        var sw = Stopwatch.StartNew();

        // Chatbot:Provider = None → yapay zekâ kapalı, doğrudan anahtar kelime sonucu
        if (!_cfg.AiEnabled)
            return new ChatbotReply(fallbackText, false, null, 0, 0, sw.ElapsedMilliseconds);

        try
        {
            var r = await CallAsync(new ChatRequest(messages, _cfg.MaxAnswerTokens), token);
            if (string.IsNullOrWhiteSpace(r.Text))
                throw new InvalidOperationException("Yapay zekâ servisi boş cevap döndü.");

            return new ChatbotReply(r.Text.Trim(), true, null, r.PromptTokens, r.CompletionTokens, sw.ElapsedMilliseconds);
        }
        catch (Exception ex) when (IsServiceFailure(ex, token))
        {
            _log.LogWarning(ex, "Yapay zekâ servisi cevap vermedi ({Provider}, {ElapsedMs} ms); anahtar kelime aramasına geri düşüldü.",
                _client.Name, sw.ElapsedMilliseconds);
            return new ChatbotReply(fallbackText, false, fallbackInfo, 0, 0, sw.ElapsedMilliseconds);
        }
    }

    // Zaman aşımı burada uygulanır: istemci süreye uymasa bile (WaitAsync)
    // cevap en geç TimeoutSeconds içinde döner.
    private async Task<ChatCompletionResult> CallAsync(ChatRequest request, CancellationToken token)
    {
        var timeout = TimeSpan.FromSeconds(Math.Max(1, _cfg.TimeoutSeconds));
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(timeout);
        return await _client.CompleteAsync(request, cts.Token).WaitAsync(timeout, token);
    }

    // Kullanıcı isteği kendisi iptal ettiyse (sayfayı kapattı) geri düşmeye gerek
    // yok; geri kalan her hata (ağ, zaman aşımı, bozuk cevap) servis hatasıdır.
    private static bool IsServiceFailure(Exception ex, CancellationToken token) =>
        !(ex is OperationCanceledException && token.IsCancellationRequested);
}
