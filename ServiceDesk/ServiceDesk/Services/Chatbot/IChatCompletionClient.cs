namespace ServiceDesk.Services.Chatbot;

// LLM SAĞLAYICI SOYUTLAMASI.
// Uygulamanın geri kalanı yalnızca bu arayüzü bilir; sağlayıcı değişince
// (Logging → OpenAI → başka bir servis) yalnızca Program.cs'teki kayıt değişir.
// Birim testlerinde sahte (mock) bir istemci verilir.
public interface IChatCompletionClient
{
    // Loglarda görünen sağlayıcı adı
    string Name { get; }

    Task<ChatCompletionResult> CompleteAsync(ChatRequest request, CancellationToken token);
}

// Role: "system" | "user" | "assistant"
public sealed record ChatMessage(string Role, string Content)
{
    public static ChatMessage System(string text) => new("system", text);
    public static ChatMessage User(string text) => new("user", text);
    public static ChatMessage Assistant(string text) => new("assistant", text);
}

// JsonMode: model yalnızca JSON nesnesi döndürsün (talep önerisi)
public sealed record ChatRequest(IReadOnlyList<ChatMessage> Messages, int MaxTokens, bool JsonMode = false);

public sealed record ChatCompletionResult(string Text, int PromptTokens, int CompletionTokens)
{
    public int TotalTokens => PromptTokens + CompletionTokens;
}
