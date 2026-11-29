using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using ServiceDesk.Services.Messaging;

namespace ServiceDesk.Tests.Integration;

// OTP kodunu gerçek SMS yerine bellekte tutar; test kodu buradan okuyup girer.
public sealed class FakeSmsSender : ISmsSender
{
    private readonly ConcurrentDictionary<string, string> _lastMessage = new();

    public bool IsEnabled => true;

    public Task<SendResult> SendAsync(string phoneE164, string message, CancellationToken token = default)
    {
        _lastMessage[Digits(phoneE164)] = message;
        return Task.FromResult(new SendResult(true, "FakeSms", Guid.NewGuid().ToString("N")));
    }

    // Telefona (son 10 hane) gönderilen son mesajdaki 6 haneli kod
    public string? LastCodeFor(string phone)
    {
        var digits = Digits(phone);
        var last10 = digits.Length > 10 ? digits[^10..] : digits;

        var message = _lastMessage.FirstOrDefault(kv => kv.Key.EndsWith(last10, StringComparison.Ordinal)).Value;
        if (message == null) return null;

        var match = Regex.Match(message, @"\b\d{6}\b");
        return match.Success ? match.Value : null;
    }

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());
}
