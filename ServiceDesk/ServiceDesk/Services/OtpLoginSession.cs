using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using ServiceDesk.Models;

namespace ServiceDesk.Services;

// OTP bekleyen giriş oturumu (AccountController session anahtarları).
public class OtpLoginSession
{
    private readonly IHttpContextAccessor _http;
    private readonly AuthSettings _cfg;

    public OtpLoginSession(IHttpContextAccessor http, IOptions<AuthSettings> cfg)
    {
        _http = http;
        _cfg = cfg.Value;
    }

    private ISession Session => _http.HttpContext!.Session;

    public bool HasPending(out string? timeoutMessage)
    {
        timeoutMessage = null;
        if (Session.GetInt32(SessionKeys.PendingUserId) is null ||
            string.IsNullOrEmpty(Session.GetString(SessionKeys.PendingPhone)))
            return false;

        if (GetTime(SessionKeys.PendingStartedAt) is not { } started ||
            AppTime.UtcNow - started > TimeSpan.FromMinutes(_cfg.PendingLoginMinutes))
        {
            ClearPending();
            timeoutMessage = "Doğrulama adımı zaman aşımına uğradı. Lütfen yeniden giriş yapın.";
            return false;
        }
        return true;
    }

    public void FillVerifyVm(OtpVerifyVm vm)
    {
        var now = AppTime.UtcNow;
        Enum.TryParse<OtpDeliveryChannel>(Session.GetString(SessionKeys.Channel), out var channel);

        vm.MaskedPhone = MaskPhone(Session.GetString(SessionKeys.PendingPhone)!);
        vm.Channel = channel;
        vm.SecondsLeft = GetTime(SessionKeys.ExpiresAt) is { } exp ? Math.Max(0, (int)(exp - now).TotalSeconds) : 0;
        vm.ResendInSeconds = GetTime(SessionKeys.SentAt) is { } sent
            ? Math.Max(0, (int)Math.Ceiling((sent.AddSeconds(_cfg.OtpResendCooldownSeconds) - now).TotalSeconds))
            : 0;
        vm.SendsLeft = Math.Max(0, _cfg.OtpMaxSends - (Session.GetInt32(SessionKeys.SendCount) ?? 0));
        vm.AttemptsLeft = Math.Max(0, _cfg.OtpMaxAttempts - (Session.GetInt32(SessionKeys.Attempts) ?? 0));
    }

    public void ClearPending()
    {
        foreach (var key in new[]
                 {
                     SessionKeys.PendingUserId, SessionKeys.PendingPhone, SessionKeys.PendingStartedAt,
                     SessionKeys.ReturnUrl, SessionKeys.Code, SessionKeys.Channel, SessionKeys.ExpiresAt,
                     SessionKeys.SentAt, SessionKeys.SendCount, SessionKeys.Attempts
                 })
            Session.Remove(key);
    }

    public void SetTime(string key, DateTime utc) =>
        Session.SetString(key, utc.ToString("O", CultureInfo.InvariantCulture));

    public DateTime? GetTime(string key) =>
        DateTime.TryParse(Session.GetString(key), CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var t) ? t : null;

    public static string MaskPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length < 7) return "***";
        return $"{digits[..4]} *** ** {digits[^2..]}";
    }
}
