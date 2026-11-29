using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace ServiceDesk.Services.Chatbot;

// GERÇEK SAĞLAYICI (Chatbot:Provider = OpenAI).
//
// OpenAI'nin /v1/chat/completions sözleşmesini kullanır; aynı sözleşmeyi
// sunan servislerle de çalışır (ör. yerelde Ollama:
// http://localhost:11434/v1/chat/completions). Adres ve model appsettings'ten,
// anahtar user-secrets / ortam değişkeninden (Chatbot__ApiKey) gelir.
//
// Hata veya zaman aşımında istisna fırlatır; ChatbotEngine bunu yakalayıp
// anahtar kelime aramasına geri düşer.
public class OpenAiChatClient : IChatCompletionClient
{
    private readonly HttpClient _http;
    private readonly ChatbotSettings _cfg;

    public OpenAiChatClient(HttpClient http, IOptions<ChatbotSettings> cfg)
    {
        _http = http;
        _cfg = cfg.Value;
    }

    public string Name => "OpenAI";

    public async Task<ChatCompletionResult> CompleteAsync(ChatRequest request, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(_cfg.ApiKey))
            throw new InvalidOperationException(
                "Chatbot:ApiKey tanımlı değil (dotnet user-secrets veya Chatbot__ApiKey ortam değişkeni).");

        var body = new Dictionary<string, object?>
        {
            ["model"] = _cfg.Model,
            ["messages"] = request.Messages.Select(m => new { role = m.Role, content = m.Content }).ToList(),
            ["max_tokens"] = request.MaxTokens,
            ["temperature"] = 0.2
        };
        if (request.JsonMode) body["response_format"] = new { type = "json_object" };

        using var message = new HttpRequestMessage(HttpMethod.Post, _cfg.ApiUrl)
        {
            Content = JsonContent.Create(body)
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cfg.ApiKey);

        using var response = await _http.SendAsync(message, token);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: token);
        var root = doc.RootElement;

        var text = root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";

        int promptTokens = 0, completionTokens = 0;
        if (root.TryGetProperty("usage", out var usage))
        {
            if (usage.TryGetProperty("prompt_tokens", out var p)) promptTokens = p.GetInt32();
            if (usage.TryGetProperty("completion_tokens", out var c)) completionTokens = c.GetInt32();
        }

        return new ChatCompletionResult(text, promptTokens, completionTokens);
    }
}
