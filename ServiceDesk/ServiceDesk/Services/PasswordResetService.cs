using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ServiceDesk.Data;
using ServiceDesk.Models;

namespace ServiceDesk.Services;

// Şifre sıfırlama token üretimi / doğrulama / tüketme (AccountController'dan ayrıldı).
public class PasswordResetService
{
    private readonly AppDbContext _db;
    private readonly PasswordHistoryService _passwordHistory;
    private readonly AuthSettings _cfg;

    public PasswordResetService(AppDbContext db, PasswordHistoryService passwordHistory, IOptions<AuthSettings> cfg)
    {
        _db = db;
        _passwordHistory = passwordHistory;
        _cfg = cfg.Value;
    }

    public async Task<(AppUser? User, string? RawToken)> IssueTokenAsync(string email)
    {
        email = email.Trim();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email && u.IsActive);
        if (user is null) return (null, null);

        var eski = await _db.PasswordResetTokens
            .Where(t => t.UserId == user.Id && t.UsedAt == null)
            .ToListAsync();
        foreach (var t in eski) t.UsedAt = AppTime.UtcNow;

        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        _db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = HashToken(raw),
            ExpiresAt = AppTime.UtcNow.AddHours(_cfg.PasswordResetHours),
            CreatedAt = AppTime.UtcNow
        });
        await _db.SaveChangesAsync();
        return (user, raw);
    }

    public async Task<PasswordResetToken?> FindUsableAsync(string? rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return null;
        var hash = HashToken(rawToken);
        var entry = await _db.PasswordResetTokens
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.UsedAt == null);
        if (entry is null) return null;
        return AppTime.UtcNow <= entry.ExpiresAt ? entry : null;
    }

    // null = başarı; aksi halde ModelState'e yazılacak hata
    public async Task<string?> CompleteAsync(PasswordResetToken entry, string newPassword)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == entry.UserId && u.IsActive);
        if (user is null) return "Hesap bulunamadı veya pasif durumda.";

        if (await _passwordHistory.ReuseErrorAsync(user, newPassword) is { } reuseErr)
            return reuseErr;

        await _passwordHistory.SetPasswordAsync(user, newPassword);
        entry.UsedAt = AppTime.UtcNow;

        var diger = await _db.PasswordResetTokens
            .Where(t => t.UserId == user.Id && t.UsedAt == null && t.Id != entry.Id)
            .ToListAsync();
        foreach (var t in diger) t.UsedAt = AppTime.UtcNow;

        await _db.SaveChangesAsync();
        return null;
    }

    public static string HashToken(string raw)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(bytes);
    }
}
