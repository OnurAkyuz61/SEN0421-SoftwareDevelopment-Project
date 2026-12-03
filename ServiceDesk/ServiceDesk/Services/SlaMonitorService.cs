using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services.Escalations;
using ServiceDesk.Services.Notifications;

namespace ServiceDesk.Services;

// Dakikada bir açık talepleri tarar; süresi yaklaşanı uyarır, aşanı ihlal
// olarak işaretler ve eskalasyon kurallarına göre yükseltir.
//
// Önceden bu iş talep listesi sayfasının GET isteği içinde yapılıyordu:
// listeyi kimse açmazsa eskalasyon hiç oluşmuyordu. Artık uygulama açık
// olduğu sürece kendi başına çalışır.
public class SlaMonitorService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    // Politikası olmayan (eski) talepler için varsayılan uyarı eşiği;
    // diğerlerinde eşik SlaPolicy.WarningMinutesBefore'dan okunur
    private const int DefaultWarningMinutes = 120;

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<SlaMonitorService> _log;

    public SlaMonitorService(IServiceScopeFactory scopes, ILogger<SlaMonitorService> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        // Uygulama açılır açılmaz bir tur at, sonra dakikada bir
        do
        {
            try
            {
                await ScanAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Tarama sürerken bir kullanıcı aynı talebi güncelledi; kullanıcının
                // değişikliği korunur, talep bir sonraki turda yeniden değerlendirilir
                _log.LogInformation("SLA taraması eşzamanlı bir talep güncellemesine denk geldi; sonraki turda tekrar denenecek");
            }
            catch (Exception ex)
            {
                // Bir tur hata alırsa servis ölmemeli; sonraki turda tekrar dener
                _log.LogError(ex, "SLA taraması başarısız oldu");
            }
        }
        while (await SafeWaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> SafeWaitAsync(PeriodicTimer timer, CancellationToken token)
    {
        try { return await timer.WaitForNextTickAsync(token); }
        catch (OperationCanceledException) { return false; }
    }

    // Tek tarama turu. Arka plan döngüsü bunu dakikada bir çağırır; testler
    // ve smoke senaryoları (eskalasyon) zamanlayıcıyı beklemeden çağırabilir.
    public Task RunOnceAsync(CancellationToken token = default) => ScanAsync(token);

    private async Task ScanAsync(CancellationToken token)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notify = scope.ServiceProvider.GetRequiredService<NotificationService>();
        var nc = scope.ServiceProvider.GetRequiredService<NonconformityService>();
        var escalation = scope.ServiceProvider.GetRequiredService<EscalationService>();

        var now = AppTime.UtcNow;

        // Açık ve ilgilenilmesi gereken talepler — filtreleme SQL tarafında.
        // "Müşteri bekleniyor" durumundaki talepler taranmaz: SLA sayacı durmuş.
        var tickets = await db.Tickets
            .Include(t => t.Assignee)
            .Include(t => t.AssignedTeam)
            .Include(t => t.SlaPolicy)
            .Where(t => t.ResolvedAt == null
                        && (t.Status == TicketStatus.New || t.Status == TicketStatus.InProgress)
                        && (t.SlaDueAt <= now.AddMinutes(t.SlaPolicy != null ? t.SlaPolicy.WarningMinutesBefore : DefaultWarningMinutes)
                            || t.IsSlaBreached
                            || (!t.IsFirstResponseBreached && t.FirstRespondedAt == null
                                && t.FirstResponseDueAt != null && t.FirstResponseDueAt < now)))
            .ToListAsync(token);

        if (tickets.Count == 0) return;

        var rules = await db.EscalationRules
            .Where(r => r.IsActive)
            .OrderBy(r => r.Level)
            .ToListAsync(token);

        var changed = false;

        foreach (var t in tickets)
        {
            // 0) İlk yanıt ihlali — çözüm ihlalinden ayrı, bir kez işaretlenir
            if (IsFirstResponseBreachDue(t, now))
            {
                t.IsFirstResponseBreached = true;
                t.FirstResponseBreachedAt = now;

                await NotifyOwnersAsync(db, notify, t, NotificationType.SlaBreach,
                    $"İlk yanıt süresi aşıldı: {Ui.TicketNo(t)} {t.Title}",
                    "Talebe henüz kullanıcıya görünen bir yanıt yazılmadı.", EmailTemplates.SlaBreach);

                changed = true;
            }

            // 1) SLA yaklaşıyor uyarısı — talep başına bir kez, eşik politikadan
            var warnMinutes = t.SlaPolicy?.WarningMinutesBefore ?? DefaultWarningMinutes;
            if (IsWarningDue(t, now, warnMinutes))
            {
                var kalan = (int)(t.SlaDueAt - now).TotalMinutes;
                await NotifyOwnersAsync(db, notify, t, NotificationType.SlaWarning,
                    $"SLA yaklaşıyor: {Ui.TicketNo(t)} {t.Title}",
                    $"Çözüm süresinin dolmasına {kalan} dakika kaldı.", EmailTemplates.SlaWarning);

                t.SlaWarningSentAt = now;
                changed = true;
            }

            // 2) İhlal tespiti — bir kez işaretlenir
            if (IsBreachDue(t, now))
            {
                t.IsSlaBreached = true;
                t.SlaBreachedAt = now;
                t.IsEscalated = true;

                await NotifyOwnersAsync(db, notify, t, NotificationType.SlaBreach,
                    $"SLA ihlali: {Ui.TicketNo(t)} {t.Title}",
                    "Çözüm süresi aşıldı, talep eskalasyona alındı.", EmailTemplates.SlaBreach);

                // İhlal bir kalite kaydı doğurur (ISO 9001 md. 10.2)
                await nc.QueueForSlaBreachAsync(t);

                changed = true;
            }

            // 3) Eskalasyon seviyeleri — gecikme büyüdükçe yükselir
            if (t.IsSlaBreached)
            {
                var overdue = (int)(now - t.SlaDueAt).TotalMinutes;

                // Kurallar EscalationService'te uygulanır: hedef (rol / ekip lideri),
                // yedek atama, öncelik artırma ve seviyeye özel bildirim şablonu
                foreach (var rule in EscalationPolicy.DueRules(rules, t.EscalationLevel, overdue).ToList())
                {
                    await escalation.ApplyAsync(t, rule, overdue, token: token);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(token);
            notify.SignalDelivery();
        }
    }

    // ───── Zaman kararları (saf; birim testi: BackgroundJobTimingTests) ──────

    // İlk yanıt süresi doldu ve henüz işaretlenmedi
    public static bool IsFirstResponseBreachDue(Ticket t, DateTime nowUtc) =>
        !t.IsFirstResponseBreached && t.FirstRespondedAt == null
        && t.FirstResponseDueAt != null && nowUtc > t.FirstResponseDueAt;

    // Çözüm süresine warnMinutes ya da daha az kaldı; uyarı bir kez gider
    public static bool IsWarningDue(Ticket t, DateTime nowUtc, int warnMinutes) =>
        !t.IsSlaBreached && t.SlaDueAt > nowUtc && t.SlaWarningSentAt == null
        && t.SlaDueAt <= nowUtc.AddMinutes(warnMinutes);

    // Çözüm süresi aşıldı ve henüz ihlal olarak işaretlenmedi
    public static bool IsBreachDue(Ticket t, DateTime nowUtc) =>
        !t.IsSlaBreached && nowUtc > t.SlaDueAt;

    // Atanan kişi varsa ona, yoksa tüm destek ekibine
    private static async Task NotifyOwnersAsync(
        AppDbContext db, NotificationService notify, Ticket t,
        NotificationType type, string title, string message, string? templateKey = null)
    {
        if (t.AssigneeId != null)
            notify.Queue(t.AssigneeId.Value, type, title, message, t.Id, templateKey);
        else
            await notify.QueueToRoleAsync(UserRole.Agent, type, title, message, t.Id, templateKey: templateKey);
    }
}
