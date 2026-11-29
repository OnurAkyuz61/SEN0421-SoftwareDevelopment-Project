using System.Text.Json;

namespace ServiceDesk.Services.Chatbot;

// Chatbot'un önerdiği talep taslağı (Portal/Create formunu doldurmak için)
public sealed record TicketDraft(string Title, string Description, int? CategoryId);

// Oturum (Session) bazlı sohbet geçmişi ve talep taslağı.
// Geçmiş yalnızca bu oturumda tutulur, veritabanına yazılmaz; "Yeni sohbet"
// düğmesi (POST /Chatbot/Reset) siler, oturum kapanınca kendiliğinden gider.
public static class ChatbotSession
{
    public const string HistoryKey = "Chatbot.History";
    public const string DraftKey = "Chatbot.TicketDraft";

    public static List<ChatMessage> GetHistory(ISession session)
    {
        var json = session.GetString(HistoryKey);
        if (string.IsNullOrEmpty(json)) return new List<ChatMessage>();

        try { return JsonSerializer.Deserialize<List<ChatMessage>>(json) ?? new List<ChatMessage>(); }
        catch (JsonException) { return new List<ChatMessage>(); }
    }

    public static void Append(ISession session, string question, string answer, int maxMessages)
    {
        var list = GetHistory(session);
        list.Add(ChatMessage.User(question));
        list.Add(ChatMessage.Assistant(answer));
        session.SetString(HistoryKey, JsonSerializer.Serialize(Trim(list, maxMessages)));
    }

    // Yalnızca son N mesaj bağlama girer (maliyet + odak)
    public static List<ChatMessage> Trim(List<ChatMessage> list, int maxMessages)
    {
        var max = Math.Max(0, maxMessages);
        return list.Count <= max ? list : list.Skip(list.Count - max).ToList();
    }

    public static void Clear(ISession session)
    {
        session.Remove(HistoryKey);
        session.Remove(DraftKey);
    }

    public static void SaveDraft(ISession session, TicketDraft draft) =>
        session.SetString(DraftKey, JsonSerializer.Serialize(draft));

    // Taslak bir kez kullanılır: okunduktan sonra silinir
    public static TicketDraft? TakeDraft(ISession session)
    {
        var json = session.GetString(DraftKey);
        if (string.IsNullOrEmpty(json)) return null;
        session.Remove(DraftKey);

        try { return JsonSerializer.Deserialize<TicketDraft>(json); }
        catch (JsonException) { return null; }
    }
}
