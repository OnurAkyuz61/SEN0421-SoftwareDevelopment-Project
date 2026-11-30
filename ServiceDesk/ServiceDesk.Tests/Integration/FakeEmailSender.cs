using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// Gönderilen e-postaları bellekte tutar. Development ortamında
// LoggingEmailSender aynı içeriği loga yazıyor; testin davet / sıfırlama
// bağlantısını "log'dan alması" ile aynı şey, yalnızca okunabilir hâli.
public sealed class FakeEmailSender : IEmailSender
{
    public sealed record Sent(string To, string Subject, string HtmlBody, string? PlainText);

    private readonly ConcurrentQueue<Sent> _sent = new();

    public IReadOnlyList<Sent> All => _sent.ToList();

    public Task SendAsync(string to, string subject, string htmlBody, string? plainText = null)
    {
        _sent.Enqueue(new Sent(to, subject, htmlBody, plainText));
        return Task.CompletedTask;
    }

    public void Clear() => _sent.Clear();

    public Sent? LastTo(string email) =>
        _sent.LastOrDefault(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase));

    public int CountTo(string email) =>
        _sent.Count(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase));

    // E-posta gövdesindeki ilk /Account/... bağlantısını (davet veya şifre
    // sıfırlama) yol + sorgu dizesi olarak döner.
    public string? LinkTo(string email)
    {
        var mail = LastTo(email);
        if (mail == null) return null;

        var text = WebUtility.HtmlDecode(mail.PlainText ?? mail.HtmlBody);
        var match = Regex.Match(text, @"https?://[^\s""<]+/Account/[^\s""<]+");
        if (!match.Success) return null;

        var uri = new Uri(match.Value);
        return uri.PathAndQuery;
    }

    // Davet bağlantısındaki ham token (hash'lenmemiş hâli yalnızca e-postada olur)
    public string? TokenTo(string email)
    {
        var link = LinkTo(email);
        if (link == null) return null;

        var match = Regex.Match(link, @"[?&]token=([^&]+)");
        return match.Success ? WebUtility.UrlDecode(match.Groups[1].Value) : null;
    }
}
