using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services.Notifications;

namespace ServiceDesk.Services;

// TicketsController'dan ayrılan birleştirme / takipçi / etiket / toplu atama
// (ISO/IEC 25010 — bakım yapılabilirlik). Controller HTTP / TempData ile ilgilenir;
// iş kuralları burada kalır.
public class TicketCollaborationService
{
    private readonly AppDbContext _db;
    private readonly NotificationService _notify;
    private readonly TicketSlaService _sla;

    public TicketCollaborationService(AppDbContext db, NotificationService notify, TicketSlaService sla)
    {
        _db = db;
        _notify = notify;
        _sla = sla;
    }

    public sealed record BulkAssignResult(int Assigned, IReadOnlyList<int> AssignedIds, IReadOnlyList<int> SkippedIds);
    public sealed record OpResult(bool Ok, string Message, int? RedirectTicketId = null, bool Conflict = false);

    public async Task<(string? Error, BulkAssignResult? Result, bool Conflict)> BulkAssignAsync(
        AppUser actor, IReadOnlyList<int> ticketIds, int? assigneeId)
    {
        var ids = ticketIds.Distinct().ToList();
        if (ids.Count == 0) return ("En az bir talep seçin.", null, false);
        if (ids.Count > 200) return ("Tek seferde en fazla 200 talep atanabilir.", null, false);

        if (assigneeId != null &&
            !await _db.Users.AnyAsync(u => u.Id == assigneeId && u.IsActive && u.Role != UserRole.User))
            return ("Seçilen kişiye talep atanamaz.", null, false);

        var tickets = await _db.Tickets.VisibleTo(actor).Where(t => ids.Contains(t.Id)).ToListAsync();
        var atanan = new List<int>();

        foreach (var t in tickets)
        {
            if (TicketWorkflow.IsFinished(t.Status) || t.AssigneeId == assigneeId) continue;

            t.AssigneeId = assigneeId;
            atanan.Add(t.Id);

            if (assigneeId != null && assigneeId != actor.Id)
                _notify.Queue(assigneeId.Value, NotificationType.Assigned,
                    $"Size atandı: {Ui.TicketNo(t)} {t.Title}",
                    $"Hedef çözüm: {AppTime.ToLocal(t.SlaDueAt):dd.MM.yyyy HH:mm}", t.Id);
        }

        if (atanan.Count > 0)
        {
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException)
            {
                TicketConcurrency.DiscardChanges(_db);
                return ("Seçilen taleplerden biri bu sırada başkası tarafından güncellendi; tekrar deneyin.", null, true);
            }
            _notify.SignalDelivery();
        }

        return (null, new BulkAssignResult(atanan.Count, atanan, ids.Except(atanan).ToList()), false);
    }

    public async Task<OpResult> MergeAsync(AppUser actor, int duplicateId, string? target, string? rowVersion)
    {
        var dup = await _db.Tickets.Include(t => t.Followers).FirstOrDefaultAsync(t => t.Id == duplicateId);
        if (dup == null || !TicketScope.CanSee(actor, dup))
            return new OpResult(false, "notfound");
        if (TicketConcurrency.Expect(_db, dup, rowVersion))
            return new OpResult(false, "conflict", Conflict: true);

        target = target?.Trim();
        var hedefId = int.TryParse(target?.TrimStart('#'), out var n) ? n : 0;
        var main = string.IsNullOrEmpty(target) ? null
            : await _db.Tickets.FirstOrDefaultAsync(t => t.Number == target || t.Id == hedefId);

        string? hata =
            main == null || !TicketScope.CanSee(actor, main) ? "Asıl talep bulunamadı."
            : main.Id == dup.Id ? "Talep kendisiyle birleştirilemez."
            : TicketWorkflow.IsFinished(dup.Status) ? "Çözülmüş veya kapanmış talep birleştirilemez."
            : main.Status == TicketStatus.Closed ? "Asıl talep kapanmış; birleştirme yapılamaz."
            : main.MergedIntoTicketId != null ? "Asıl talep de başka bir talebe birleştirilmiş."
            : !TicketWorkflow.CanTransition(dup, TicketStatus.Closed).Allowed ? "Bu talep kapatılamaz."
            : null;
        if (hata != null) return new OpResult(false, hata);

        var now = AppTime.UtcNow;
        dup.MergedIntoTicketId = main!.Id;
        dup.ResolutionCode = ResolutionCode.Duplicate;
        dup.RootCause = $"{Ui.TicketNo(main)} ile birleştirildi.";
        await _sla.ApplyStatusAsync(dup, TicketStatus.Closed, now);

        var mevcutTakipciler = await _db.TicketFollowers
            .Where(f => f.TicketId == main.Id).Select(f => f.UserId).ToListAsync();
        var adayIdler = dup.Followers.Select(f => f.UserId).Append(dup.RequesterId)
            .Where(u => u != main.RequesterId && !mevcutTakipciler.Contains(u))
            .Distinct()
            .ToList();
        var adaylar = await _db.Users.AsNoTracking()
            .Where(u => adayIdler.Contains(u.Id) && u.IsActive)
            .ToListAsync();
        foreach (var aday in adaylar.Where(a => TicketScope.CanSearch(a, main)))
            _db.TicketFollowers.Add(new TicketFollower { TicketId = main.Id, UserId = aday.Id, AddedAt = now });

        _db.TicketComments.Add(new TicketComment
        {
            TicketId = dup.Id, AuthorId = actor.Id, IsInternal = false, CreatedAt = now,
            Body = $"Bu talep {Ui.TicketNo(main)} numaralı talep ile birleştirildi. Gelişmeler o talep üzerinden yürütülecek."
        });
        _db.TicketComments.Add(new TicketComment
        {
            TicketId = main.Id, AuthorId = actor.Id, IsInternal = true, CreatedAt = now,
            Body = $"{Ui.TicketNo(dup)} ({dup.RequesterName}) bu talebe birleştirildi: {dup.Title}"
        });

        _notify.Queue(dup.RequesterId, NotificationType.NewComment,
            $"Talebiniz birleştirildi: {Ui.TicketNo(dup)}",
            $"Talebiniz {Ui.TicketNo(main)} ile birleştirildi.", dup.Id);

        TicketConcurrency.Touch(_db, main);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            TicketConcurrency.DiscardChanges(_db);
            return new OpResult(false, "conflict", Conflict: true);
        }
        _notify.SignalDelivery();

        return new OpResult(true, $"{Ui.TicketNo(dup)}, {Ui.TicketNo(main)} ile birleştirildi.", main.Id);
    }

    public async Task<OpResult> AddFollowerAsync(AppUser actor, int ticketId, int userId)
    {
        var ticket = await _db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ticketId);
        if (ticket == null || !TicketScope.CanSee(actor, ticket))
            return new OpResult(false, "notfound");

        var aday = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
        if (aday == null)
            return new OpResult(false, "Seçilen kullanıcı takipçi olarak eklenemez.");
        if (!TicketScope.CanSearch(aday, ticket))
            return new OpResult(false,
                $"{aday.FullName} bu talebi göremediği için takipçi olarak eklenemez: " +
                "takipçi, talebe yazılan yanıtların bildirimini alır ve talebi açabilmelidir.");
        if (userId == ticket.RequesterId)
            return new OpResult(false, "Talep sahibi zaten bilgilendiriliyor.");
        if (await _db.TicketFollowers.AnyAsync(f => f.TicketId == ticketId && f.UserId == userId))
            return new OpResult(false, "Bu kullanıcı zaten takipçi.");

        _db.TicketFollowers.Add(new TicketFollower { TicketId = ticketId, UserId = userId });
        try
        {
            await _db.SaveChangesAsync();
            return new OpResult(true, "Takipçi eklendi.");
        }
        catch (DbUpdateException ex) when (AppDbContext.IsUniqueViolation(ex))
        {
            return new OpResult(false, "Bu kullanıcı zaten takipçi.");
        }
    }

    public async Task<OpResult> RemoveFollowerAsync(AppUser actor, int ticketId, int userId)
    {
        if (!await _db.Tickets.VisibleTo(actor).AnyAsync(t => t.Id == ticketId))
            return new OpResult(false, "notfound");

        var f = await _db.TicketFollowers.FirstOrDefaultAsync(x => x.TicketId == ticketId && x.UserId == userId);
        if (f != null)
        {
            _db.TicketFollowers.Remove(f);
            await _db.SaveChangesAsync();
            return new OpResult(true, "Takipçi çıkarıldı.");
        }
        return new OpResult(true, "");
    }

    public async Task<OpResult> UpdateTagsAsync(AppUser actor, int ticketId, string? tags, string? rowVersion)
    {
        var ticket = await _db.Tickets.FindAsync(ticketId);
        if (ticket == null || !TicketScope.CanSee(actor, ticket))
            return new OpResult(false, "notfound");
        if (TicketConcurrency.Expect(_db, ticket, rowVersion))
            return new OpResult(false, "conflict", Conflict: true);

        var (value, error) = TicketTags.Parse(tags);
        if (error != null) return new OpResult(false, error);

        ticket.Tags = value;
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            TicketConcurrency.DiscardChanges(_db);
            return new OpResult(false, "conflict", Conflict: true);
        }
        return new OpResult(true, "Etiketler kaydedildi.");
    }
}
