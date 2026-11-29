using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ServiceDesk.Data;
using ServiceDesk.Models;

namespace ServiceDesk.Services;

// Yönetim gözden geçirme paketini (md. 9.3) kurar.
//
// YALNIZCA OKUMA: tüm sorgular AsNoTracking, hiçbir yerde SaveChanges yok,
// yeni kayıt üretilmez. Rapor var olan ölçümleri (KPI snapshot, uygunsuzluk,
// anket, bilgi bankası, ek dosya, eskalasyon, onay) tek dönemsel sayfada
// birleştirir.
//
// Hesaplar saf sınıflarda: ManagementReviewPolicy (KPI toplama, zayıf
// boyutlar, CSV) ve NonconformityReportPolicy (kaynak kırılımı). Burada
// yalnızca sorgu var — rapor ekranı ile CSV aynı kaynaktan beslenir, ikisi
// birbirinden ayrı düşemez.
public class ManagementReviewService
{
    // Listelerde gösterilecek satır sayısı: rapor tek sayfada yazdırılabilsin
    private const int TopCount = 10;

    private readonly AppDbContext _db;
    private readonly QualitySettings _quality;
    private readonly UploadSettings _uploads;

    public ManagementReviewService(AppDbContext db, IOptions<QualitySettings> quality,
                                   IOptions<UploadSettings> uploads)
    {
        _db = db;
        _quality = quality.Value;
        _uploads = uploads.Value;
    }

    public double LowSatisfactionThreshold => _quality.LowSatisfactionThreshold;

    public async Task<ManagementReviewReport> BuildAsync(ManagementReviewPeriod period,
                                                         CancellationToken token = default)
    {
        var previous = period.Previous();
        var now = AppTime.UtcNow;

        return new ManagementReviewReport(
            Period: period,
            PreviousPeriod: previous,
            Kpi: await KpiAsync(period, token),
            PreviousKpi: await KpiAsync(previous, token),
            Nonconformities: await NonconformitiesAsync(period, now, token),
            Survey: await SurveyAsync(period, token),
            Knowledge: await KnowledgeAsync(period, now, token),
            Storage: await StorageAsync(period, now, token),
            Operations: await OperationsAsync(period, token),
            GeneratedAt: now);
    }

    // ───── KPI (md. 9.1.1) ───────────────────────────────────────────────

    // Kurum geneli GÜNLÜK snapshot'lar (DepartmentId == null). Aylık
    // snapshot'lar alınmaz: ikisi birlikte toplanırsa aynı talep iki kez
    // sayılır.
    private async Task<KpiAggregate> KpiAsync(ManagementReviewPeriod p, CancellationToken token)
    {
        var snapshots = await _db.KpiSnapshots.AsNoTracking()
            .Where(k => k.Period == KpiPeriod.Daily && k.DepartmentId == null
                        && k.PeriodStart >= p.FromUtc && k.PeriodStart < p.ToUtc)
            .ToListAsync(token);

        return ManagementReviewPolicy.AggregateKpi(snapshots);
    }

    // ───── Uygunsuzluk (md. 10.2) ────────────────────────────────────────

    // Kırılım, uygunsuzluk raporunun kullandığı saf sınıfın aynısıyla
    // hesaplanır: iki ekranda farklı sayı görünmesin.
    private async Task<List<NonconformitySourceStat>> NonconformitiesAsync(
        ManagementReviewPeriod p, DateTime now, CancellationToken token)
    {
        var rows = await _db.Nonconformities.AsNoTracking()
            .Where(n => n.DetectedAt >= p.FromUtc && n.DetectedAt < p.ToUtc)
            .Select(n => new NonconformityReportRow(
                n.Id, n.Source, n.Status, n.DetectedAt, n.DueAt, n.ClosedAt,
                n.EffectivenessVerified == true && n.VerifiedById != null,
                n.Attachments.Count,
                n.Responsible == null ? null : n.Responsible.FirstName + " " + n.Responsible.LastName,
                n.TicketId,
                n.Ticket == null ? null : n.Ticket.Number,
                n.Description))
            .ToListAsync(token);

        return NonconformityReportPolicy.Summarize(rows, now);
    }

    // ───── Anket ve CSAT (md. 9.1.2) ─────────────────────────────────────

    private async Task<SurveySection> SurveyAsync(ManagementReviewPeriod p, CancellationToken token)
    {
        // Yanıtın kendisi dönem içinde doldurulmuş olmalı: talebin açılış
        // tarihine göre süzmek, dönem sonunda gelen değerlendirmeleri
        // raporun dışında bırakırdı.
        var answers = await _db.SurveyAnswers.AsNoTracking()
            .Where(a => a.Response!.CreatedAt >= p.FromUtc && a.Response.CreatedAt < p.ToUtc)
            .Select(a => new
            {
                a.ResponseId,
                a.Score,
                a.QuestionId,
                Question = a.Question!.Text,
                Created = a.Response!.CreatedAt
            })
            .ToListAsync(token);

        var responseCount = await _db.SurveyResponses.AsNoTracking()
            .CountAsync(r => r.CreatedAt >= p.FromUtc && r.CreatedAt < p.ToUtc, token);

        var commentCount = await _db.SurveyResponses.AsNoTracking()
            .CountAsync(r => r.CreatedAt >= p.FromUtc && r.CreatedAt < p.ToUtc
                             && r.Comment != null && r.Comment != "", token);

        // Yanıt oranının paydası dönemde ÇÖZÜLEN talep (KpiService ile aynı
        // tanım): anket yalnızca çözülen talep için sorulur
        var resolved = await _db.Tickets.AsNoTracking()
            .CountAsync(t => t.ResolvedAt != null && t.ResolvedAt >= p.FromUtc && t.ResolvedAt < p.ToUtc, token);

        // Yanıt bazında ortalama: "eşik altı yanıt" sayısı tek cevaptan değil
        // yanıtın kendi ortalamasından çıkar (NonconformityService ile aynı kural)
        var perResponse = answers
            .GroupBy(a => a.ResponseId)
            .Select(g => new { Ortalama = g.Average(a => a.Score), Ay = AyBasi(g.First().Created) })
            .ToList();

        var dimensions = answers
            .GroupBy(a => new { a.QuestionId, a.Question })
            .Select(g => new SurveyDimension(g.Key.QuestionId, g.Key.Question, g.Count(), g.Average(a => a.Score)))
            .OrderBy(d => d.Average)
            .ToList();

        // Eğilim: aylık kovalar, dönem içinde kronolojik
        var trend = perResponse
            .GroupBy(r => r.Ay)
            .OrderBy(g => g.Key)
            .Select(g => new CsatTrendPoint(
                g.Key, g.Count(), g.Average(r => r.Ortalama),
                g.Count(r => r.Ortalama < _quality.LowSatisfactionThreshold)))
            .ToList();

        return new SurveySection(
            ResponseCount: responseCount,
            AnswerCount: answers.Count,
            Average: answers.Count == 0 ? 0 : answers.Average(a => a.Score),
            LowCount: perResponse.Count(r => r.Ortalama < _quality.LowSatisfactionThreshold),
            CommentCount: commentCount,
            ResolvedTickets: resolved,
            // %100'de sınırlanır: değerlendirildikten sonra yeniden açılan
            // talep yanıtı korur ama ResolvedAt'i boşalır
            ResponseRate: resolved == 0 ? 0m : Math.Min(100m, Math.Round(100m * responseCount / resolved, 1)),
            Dimensions: dimensions,
            Trend: trend);
    }

    // Yerel ayın ilk günü: eğilim kovaları kullanıcının gördüğü takvime göre
    private static DateTime AyBasi(DateTime utc)
    {
        var local = AppTime.ToLocal(utc);
        return new DateTime(local.Year, local.Month, 1);
    }

    // ───── Bilgi bankası (md. 7.5 / 10.3) ────────────────────────────────

    private async Task<KnowledgeSection> KnowledgeAsync(
        ManagementReviewPeriod p, DateTime now, CancellationToken token)
    {
        // Yayındaki makaleler küçük bir projeksiyonla okunur; sınıflandırma
        // kullanılmayan makale raporunun kullandığı saf sınıfın aynısı
        var published = await _db.KnowledgeArticles.AsNoTracking()
            .Where(a => a.Status == KnowledgeArticleStatus.Published)
            .Select(a => new
            {
                a.Id, a.Title, a.UsedCount, a.LastUsedAt, a.CreatedAt,
                a.HelpfulCount, a.NotHelpfulCount
            })
            .ToListAsync(token);

        var lines = published
            .Select(a => new ArticleLine(
                a.Id, a.Title, a.UsedCount, a.LastUsedAt, a.HelpfulCount, a.NotHelpfulCount,
                KnowledgeUsagePolicy.Classify(a.UsedCount, a.CreatedAt, a.LastUsedAt,
                    a.HelpfulCount, a.NotHelpfulCount, now)))
            .ToList();

        var byStatus = await _db.KnowledgeArticles.AsNoTracking()
            .GroupBy(a => a.Status)
            .Select(g => new { g.Key, C = g.Count() })
            .ToListAsync(token);

        int Durum(KnowledgeArticleStatus s) => byStatus.FirstOrDefault(x => x.Key == s)?.C ?? 0;

        var sorular = await _db.ChatbotQuestions.AsNoTracking()
            .Where(q => !q.IsResolved)
            .OrderByDescending(q => q.AskCount).ThenByDescending(q => q.LastAskedAt)
            .Take(TopCount)
            .ToListAsync(token);

        var cevapsiz = _db.ChatbotQuestions.AsNoTracking().Where(q => !q.IsResolved);

        return new KnowledgeSection(
            PublishedTotal: Durum(KnowledgeArticleStatus.Published),
            DraftTotal: Durum(KnowledgeArticleStatus.Draft),
            PendingApprovalTotal: Durum(KnowledgeArticleStatus.PendingApproval),
            RejectedTotal: Durum(KnowledgeArticleStatus.Rejected),
            CreatedInPeriod: await _db.KnowledgeArticles.AsNoTracking()
                .CountAsync(a => a.CreatedAt >= p.FromUtc && a.CreatedAt < p.ToUtc, token),
            // Dönemde makaleyle çözülen talep: bilgi bankasının gerçek faydası
            TicketsSolvedByArticle: await _db.Tickets.AsNoTracking()
                .CountAsync(t => t.ResolvedByArticleId != null
                                 && t.ResolvedAt != null && t.ResolvedAt >= p.FromUtc && t.ResolvedAt < p.ToUtc, token),
            NeverUsed: lines.Count(a => a.Issues.HasFlag(KnowledgeUsageIssue.NeverUsed)),
            Stale: lines.Count(a => a.Issues.HasFlag(KnowledgeUsageIssue.Stale)),
            Negative: lines.Count(a => a.Issues.HasFlag(KnowledgeUsageIssue.NegativeFeedback)),
            TopUsed: lines.Where(a => a.UsedCount > 0)
                .OrderByDescending(a => a.UsedCount).ThenByDescending(a => a.LastUsedAt)
                .Take(TopCount).ToList(),
            // Gözden geçirilecekler: olumsuz geri bildirim en önce (okuyucu
            // doğrudan "işime yaramadı" demiş)
            NeedsReview: lines.Where(a => a.Issues != KnowledgeUsageIssue.None)
                .OrderBy(a => a.Issues.HasFlag(KnowledgeUsageIssue.NegativeFeedback) ? 0 : 1)
                .ThenBy(a => a.UsedCount)
                .ThenBy(a => a.LastUsedAt ?? DateTime.MaxValue)
                .Take(TopCount).ToList(),
            UnansweredQuestionCount: await cevapsiz.CountAsync(token),
            UnansweredAskTotal: await cevapsiz.SumAsync(q => q.AskCount, token),
            TopQuestions: sorular);
    }

    // ───── Depolama ve saklama (md. 7.5.3) ───────────────────────────────

    private async Task<StorageSection> StorageAsync(
        ManagementReviewPeriod p, DateTime now, CancellationToken token)
    {
        // Global query filter kaldırılmış kayıtları düşürdüğü için koşullar
        // elle yazılır: "kaldırılmış ama diskte duran" dosyaları da saymak
        // raporun amacı (saklama süresi dolanlar temizlenecek olanlar).
        var files = _db.Attachments.IgnoreQueryFilters();
        var evidence = _db.NonconformityAttachments.IgnoreQueryFilters();

        // Saklama süresi dolmuş: AttachmentRetentionService bir sonraki turda
        // bunları diskten ve tablodan kalıcı olarak silecek
        var esik = now.AddDays(-Math.Max(1, _uploads.Retention.Days));

        // Eskiden bu bolum on uc ayri COUNT / SUM sorgusu calistiriyordu (hepsi
        // ayni iki tabloyu tariyordu). Artik tablo basina TEK sorgu: kosullu
        // toplamlar (SUM(CASE WHEN ...)). Donen sayilar birebir ayni.
        var dosya = await files
            .GroupBy(_ => 1)
            .Select(g => new DosyaSayim
            {
                AktifAdet = g.Sum(a => !a.IsDeleted ? 1 : 0),
                AktifBayt = g.Sum(a => !a.IsDeleted ? a.Size : 0L),
                DonemAdet = g.Sum(a => !a.IsDeleted && a.UploadedAt >= p.FromUtc && a.UploadedAt < p.ToUtc ? 1 : 0),
                DonemBayt = g.Sum(a => !a.IsDeleted && a.UploadedAt >= p.FromUtc && a.UploadedAt < p.ToUtc ? a.Size : 0L),
                KaldirilanAdet = g.Sum(a => a.IsDeleted ? 1 : 0),
                KaldirilanBayt = g.Sum(a => a.IsDeleted ? a.Size : 0L),
                SilmeZamaniGelen = g.Sum(a => a.IsDeleted && a.DeletedAt != null && a.DeletedAt < esik ? 1 : 0),
                Supheli = g.Sum(a => !a.IsDeleted && a.ScanStatus == AttachmentScanStatus.Suspicious ? 1 : 0),
                TaramaHatasi = g.Sum(a => !a.IsDeleted && a.ScanStatus == AttachmentScanStatus.Failed ? 1 : 0),
                TaramaBekleyen = g.Sum(a => !a.IsDeleted && a.ScanStatus == AttachmentScanStatus.Pending ? 1 : 0)
            })
            .FirstOrDefaultAsync(token) ?? new DosyaSayim();

        var kanit = await evidence
            .GroupBy(_ => 1)
            .Select(g => new DosyaSayim
            {
                AktifAdet = g.Sum(a => !a.IsDeleted ? 1 : 0),
                AktifBayt = g.Sum(a => !a.IsDeleted ? a.Size : 0L),
                DonemAdet = g.Sum(a => !a.IsDeleted && a.UploadedAt >= p.FromUtc && a.UploadedAt < p.ToUtc ? 1 : 0),
                DonemBayt = g.Sum(a => !a.IsDeleted && a.UploadedAt >= p.FromUtc && a.UploadedAt < p.ToUtc ? a.Size : 0L)
            })
            .FirstOrDefaultAsync(token) ?? new DosyaSayim();

        return new StorageSection(
            TicketFileCount: dosya.AktifAdet,
            TicketFileBytes: dosya.AktifBayt,
            EvidenceFileCount: kanit.AktifAdet,
            EvidenceFileBytes: kanit.AktifBayt,
            UploadedInPeriod: dosya.DonemAdet + kanit.DonemAdet,
            UploadedInPeriodBytes: dosya.DonemBayt + kanit.DonemBayt,
            RemovedPendingPurge: dosya.KaldirilanAdet,
            RemovedPendingPurgeBytes: dosya.KaldirilanBayt,
            PurgeDueCount: dosya.SilmeZamaniGelen,
            SuspiciousCount: dosya.Supheli,
            FailedScanCount: dosya.TaramaHatasi,
            PendingScanCount: dosya.TaramaBekleyen,
            RetentionEnabled: _uploads.Retention.Enabled,
            RetentionDays: _uploads.Retention.Days,
            OrphanScanEnabled: _uploads.OrphanScan.Enabled,
            OrphanDeletesFiles: _uploads.OrphanScan.DeleteFiles,
            TicketQuotaBytes: _uploads.TicketQuotaBytes,
            UserQuotaBytes: _uploads.UserQuotaBytes);
    }

    // ───── Eskalasyon ve onay (md. 9.3.2 c) ──────────────────────────────

    private async Task<OperationsSection> OperationsAsync(ManagementReviewPeriod p, CancellationToken token)
    {
        var esk = _db.EscalationRecords.AsNoTracking()
            .Where(e => e.OccurredAt >= p.FromUtc && e.OccurredAt < p.ToUtc);

        // Eskalasyon sayaclari tek sorguda (kosullu toplam): toplam, manuel,
        // otomatik, yedek kullanilan ve ortalama gecikme. Benzersiz talep
        // sayisi DISTINCT gerektirdigi icin ayri kalir.
        var eskSayim = await esk
            .GroupBy(_ => 1)
            .Select(g => new EskalasyonSayim
            {
                Toplam = g.Count(),
                Manual = g.Sum(e => e.IsManual ? 1 : 0),
                Otomatik = g.Sum(e => !e.IsManual ? 1 : 0),
                Yedek = g.Sum(e => e.UsedFallback ? 1 : 0),
                OrtalamaGecikme = g.Average(e => (double)e.MinutesOverdue)
            })
            .FirstOrDefaultAsync(token) ?? new EskalasyonSayim();

        var eskToplam = eskSayim.Toplam;

        var byLevel = (await esk.GroupBy(e => e.Level)
                .Select(g => new { g.Key, C = g.Count() })
                .OrderBy(x => x.Key).ToListAsync(token))
            .Select(x => (x.Key, x.C)).ToList();

        // Onay tarafı: dönemde AÇILAN değişiklik talepleri (onay süreci
        // talebin kendi yaşam döngüsüne ait)
        var changes = _db.Tickets.AsNoTracking()
            .Where(t => t.Type == TicketType.Change
                        && t.CreatedAt >= p.FromUtc && t.CreatedAt < p.ToUtc);

        var kararlar = _db.ChangeApprovals.AsNoTracking()
            .Where(a => a.DecidedAt >= p.FromUtc && a.DecidedAt < p.ToUtc);

        // Karara bağlanmış değişikliklerde karar süresi: açılıştan son karara.
        // İki tarih okunup fark bellekte alınıyor; süre hesabını SQL'e
        // bırakmak sağlayıcıya özel bir fonksiyona (DATEDIFF) bağımlılık
        // yaratırdı ve dönemdeki değişiklik sayısı küçüktür.
        var kararSureleri = (await changes
                .Where(t => t.ApprovalDecidedAt != null
                            && (t.ApprovalStatus == ApprovalStatus.Approved || t.ApprovalStatus == ApprovalStatus.Rejected))
                .Select(t => new { t.CreatedAt, Decided = t.ApprovalDecidedAt!.Value })
                .ToListAsync(token))
            .Select(x => (x.Decided - x.CreatedAt).TotalHours)
            .ToList();

        // Degisiklik talebi ve onay karari sayaclari da tablo basina tek sorgu
        var degSayim = await changes
            .GroupBy(_ => 1)
            .Select(g => new DegisiklikSayim
            {
                Toplam = g.Count(),
                Bekleyen = g.Sum(t => t.ApprovalStatus == ApprovalStatus.Pending ? 1 : 0),
                Onaylanan = g.Sum(t => t.ApprovalStatus == ApprovalStatus.Approved ? 1 : 0),
                Reddedilen = g.Sum(t => t.ApprovalStatus == ApprovalStatus.Rejected ? 1 : 0),
                YenidenGonderilen = g.Sum(t => t.ApprovalRound > 1 ? 1 : 0)
            })
            .FirstOrDefaultAsync(token) ?? new DegisiklikSayim();

        var kararSayim = await kararlar
            .GroupBy(_ => 1)
            .Select(g => new KararSayim
            {
                Toplam = g.Count(),
                Vekaletli = g.Sum(a => a.OnBehalfOfId != null ? 1 : 0)
            })
            .FirstOrDefaultAsync(token) ?? new KararSayim();

        return new OperationsSection(
            EscalationTotal: eskToplam,
            EscalationManual: eskSayim.Manual,
            EscalationAutomatic: eskSayim.Otomatik,
            EscalationFallback: eskSayim.Yedek,
            EscalatedTickets: await esk.Select(e => e.TicketId).Distinct().CountAsync(token),
            AvgMinutesOverdue: eskToplam == 0 ? 0 : eskSayim.OrtalamaGecikme,
            EscalationByLevel: byLevel,
            ChangeTotal: degSayim.Toplam,
            ApprovalPending: degSayim.Bekleyen,
            ApprovalApproved: degSayim.Onaylanan,
            ApprovalRejected: degSayim.Reddedilen,
            ApprovalDecisions: kararSayim.Toplam,
            DelegatedDecisions: kararSayim.Vekaletli,
            // Tur > 1: reddedilip düzeltilerek yeniden gönderilmiş talepler
            ResubmittedChanges: degSayim.YenidenGonderilen,
            AvgApprovalHours: kararSureleri.Count == 0
                ? null
                : Math.Round(kararSureleri.Average(), 1));
    }

    // Tek sorgulu sayac tasiyicilari. EF bu projeksiyonlari
    // SUM(CASE WHEN ...) olarak cevirir; her alan ayri bir COUNT / SUM
    // sorgusu olmaktan cikar. Tablo bossa grup olusmaz, FirstOrDefaultAsync
    // null doner ve varsayilan (sifir) nesne kullanilir.
    private sealed class DosyaSayim
    {
        public int AktifAdet { get; set; }
        public long AktifBayt { get; set; }
        public int DonemAdet { get; set; }
        public long DonemBayt { get; set; }
        public int KaldirilanAdet { get; set; }
        public long KaldirilanBayt { get; set; }
        public int SilmeZamaniGelen { get; set; }
        public int Supheli { get; set; }
        public int TaramaHatasi { get; set; }
        public int TaramaBekleyen { get; set; }
    }

    private sealed class EskalasyonSayim
    {
        public int Toplam { get; set; }
        public int Manual { get; set; }
        public int Otomatik { get; set; }
        public int Yedek { get; set; }
        public double OrtalamaGecikme { get; set; }
    }

    private sealed class DegisiklikSayim
    {
        public int Toplam { get; set; }
        public int Bekleyen { get; set; }
        public int Onaylanan { get; set; }
        public int Reddedilen { get; set; }
        public int YenidenGonderilen { get; set; }
    }

    private sealed class KararSayim
    {
        public int Toplam { get; set; }
        public int Vekaletli { get; set; }
    }
}
