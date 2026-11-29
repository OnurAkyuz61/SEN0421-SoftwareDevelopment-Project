using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using ServiceDesk.Models;

namespace ServiceDesk.Services;

// KVKK: kişisel veriler silinir / yer tutucuyla değiştirilir; Id ve talep
// geçmişi FK ile kalır. Hesap silinmez — anonimleştirilip pasifleştirilir.
public static class UserAnonymizationPolicy
{
    public const string FirstNamePlaceholder = "Anonim";
    public const string EmailDomain = "anonymized.local";

    public static string EmailPlaceholder(int userId) => $"anon-{userId}@{EmailDomain}";

    public static string LastNamePlaceholder(int userId) => $"#{userId}";

    // Talep / geçmiş kayıtlarındaki denormalize görünen ad için
    public static string FullNamePlaceholder(int userId) =>
        $"{FirstNamePlaceholder} {LastNamePlaceholder(userId)}";

    // Yer tutucu e-posta alan adı ile tanınır (anon-{id}@anonymized.local).
    public static bool IsAnonymized(string email) =>
        !string.IsNullOrEmpty(email)
        && email.EndsWith("@" + EmailDomain, StringComparison.OrdinalIgnoreCase);

    public static bool IsAnonymized(AppUser user) => IsAnonymized(user.Email);

    public static void ApplyToUser(AppUser user, string unusablePasswordHash)
    {
        user.FirstName = FirstNamePlaceholder;
        user.LastName = LastNamePlaceholder(user.Id);
        user.Email = EmailPlaceholder(user.Id);
        user.PhoneNumber = null;
        user.PasswordHash = unusablePasswordHash;
        user.PasswordChangedAt = null;
        user.MustChangePassword = false;
        user.DepartmentId = null;
        user.TeamId = null;
        user.IsActive = false;
        user.LastLoginAt = null;
        user.DailyDigestEnabled = false;
        user.LastDigestSentAt = null;
    }
}

public class UserAnonymization
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<AppUser> _hasher;
    private readonly InactiveUserTicketRelease _ticketRelease;
    private readonly AuditService _audit;

    public UserAnonymization(AppDbContext db, IPasswordHasher<AppUser> hasher,
                             InactiveUserTicketRelease ticketRelease, AuditService audit)
    {
        _db = db;
        _hasher = hasher;
        _ticketRelease = ticketRelease;
        _audit = audit;
    }

    public sealed record Result(int ReleasedTickets, bool AlreadyAnonymized);

    // Kullanıcı tracked olmalı. SaveChanges çağırmaz.
    public async Task<Result> ApplyAsync(AppUser user, int byUserId)
    {
        if (UserAnonymizationPolicy.IsAnonymized(user))
            return new Result(0, AlreadyAnonymized: true);

        var displayBefore = user.FullName;
        var oldEmail = user.Email;
        var wasActive = user.IsActive;

        // Bırakma işlemi denetim kaydı ve talep geçmişi yazıyor; oraya GERÇEK
        // ad değil yer tutucu gider. Aksi halde KVKK kapsamında sildiğimiz ad
        // tam o anda yeni kayıtlara yeniden yazılmış olurdu.
        var placeholderName = UserAnonymizationPolicy.FullNamePlaceholder(user.Id);

        var released = 0;
        if (InactiveUserTicketReleasePolicy.ShouldRelease(wasActive, isActive: false))
        {
            var release = await _ticketRelease.ApplyAsync(user.Id, byUserId, placeholderName);
            released = release.Released;
        }

        var junk = _hasher.HashPassword(user, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        UserAnonymizationPolicy.ApplyToUser(user, junk);

        var histories = await _db.PasswordHistories.Where(h => h.UserId == user.Id).ToListAsync();
        if (histories.Count > 0) _db.PasswordHistories.RemoveRange(histories);

        var resets = await _db.PasswordResetTokens.Where(t => t.UserId == user.Id).ToListAsync();
        if (resets.Count > 0) _db.PasswordResetTokens.RemoveRange(resets);

        var sessions = await _db.UserActiveSessions.Where(s => s.UserId == user.Id).ToListAsync();
        if (sessions.Count > 0) _db.UserActiveSessions.RemoveRange(sessions);

        // Aynı e-posta / UserId ile giriş denemelerindeki kişisel e-postayı scrub et
        var attempts = await _db.LoginAttempts
            .Where(a => a.UserId == user.Id || a.Email == oldEmail)
            .ToListAsync();
        foreach (var a in attempts)
            a.Email = user.Email;

        var invites = await _db.UserInvites.Where(i => i.Email == oldEmail).ToListAsync();
        foreach (var inv in invites)
        {
            inv.Email = user.Email;
            inv.FirstName = UserAnonymizationPolicy.FirstNamePlaceholder;
            inv.LastName = UserAnonymizationPolicy.LastNamePlaceholder(user.Id);
            inv.UsedAt ??= AppTime.UtcNow;
        }

        // Taleplerdeki denormalize GÖRÜNEN AD. Ticket.RequesterName kullanıcıdan
        // kopyalanmış bir alandır: liste ekranlarında, talep detayında ve CSV
        // çıktısında gösterilir. Scrub edilmezse hesap anonimleştirildikten
        // sonra kişinin adı sistemde okunmaya devam ederdi.
        var myTickets = await _db.Tickets
            .IgnoreQueryFilters()           // arşivlenmiş talepler de scrub edilir
            .Where(t => t.RequesterId == user.Id)
            .ToListAsync();
        foreach (var t in myTickets)
            t.RequesterName = placeholderName;

        // Denetim satırları: hem denormalize e-posta kolonu hem AYRINTI metni.
        //
        // Ayrıntı metni kritik işlemlerde adı ve e-postayı birlikte taşıyor
        // (ör. "#5 Ali Veli (ali@kurum.local) → pasif"). Eskiden yalnızca
        // Email KOLONU temizleniyordu; aynı e-posta Detail içinde açık
        // kalıyordu. Ayrıca o satırların UserId'si İŞLEMİ YAPAN yöneticidir,
        // bu yüzden "UserId == user.Id" süzgeci onları hiç görmüyordu.
        // Satirlar uc yoldan yakalanir:
        //   1) kullanici ISLEMI YAPAN (UserId == user.Id)
        //   2) ayrintida eski e-posta geciyor
        //   3) ayrintida "#id " kalibi geciyor — UserFieldChangeAudit ve
        //      AdminCriticalAudit hedef kullaniciyi bu bicimde yaziyor
        //      ("#6 Ali Veli: Aktif: Evet -> Hayir"). Bu satirlarin UserId'si
        //      islemi yapan YONETICI oldugu icin (1) onlari hic gormuyordu.
        var idToken = $"#{user.Id} ";
        var audits = await _db.AuditLogs
            .Where(a => a.UserId == user.Id
                        || (a.Detail != null
                            && (a.Detail.Contains(oldEmail) || a.Detail.Contains(idToken))))
            .ToListAsync();

        foreach (var a in audits)
        {
            if (a.UserId == user.Id && a.Email != null)
                a.Email = user.Email;

            if (a.Detail == null) continue;

            var detail = a.Detail.Replace(oldEmail, user.Email, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(displayBefore))
                detail = detail.Replace(displayBefore, placeholderName, StringComparison.Ordinal);

            // AuditLog.Detail: StringLength(1000)
            a.Detail = detail.Length <= 1000 ? detail : detail[..999] + "…";
        }

        // Denetim kaydı kişisel veri TAŞIMAZ: yalnızca Id ve sayılar
        _audit.Queue(AuditAction.UserAnonymized, byUserId,
            detail: $"Kullanıcı #{user.Id} anonimleştirildi (KVKK). Ad, e-posta ve telefon " +
                    $"yer tutucuya çevrildi; {myTickets.Count} talepteki görünen ad ve " +
                    $"{audits.Count} denetim kaydı scrub edildi; {released} açık talep bırakıldı.");

        return new Result(released, AlreadyAnonymized: false);
    }
}
