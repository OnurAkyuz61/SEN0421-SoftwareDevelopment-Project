using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using Microsoft.Extensions.Options;
using ServiceDesk.Filters;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Controllers;

// YÖNETİM PANELİ: ISO 9001 süreç performans göstergeleri + bekleyen işler
//
// Göstergeler SQL tarafında hesaplanır. Önceden tüm Tickets tablosu belleğe
// çekilip LINQ ile sayılıyordu; tablo büyüdükçe sayfa yavaşlıyordu.
[AuthorizeRole(UserRole.Agent, UserRole.Admin)]
public class DashboardController : Controller
{
    private const int ListSize = 5;      // yan panellerde gösterilen kayıt sayısı
    private const int TrendDays = 14;    // günlük grafik penceresi

    private readonly AppDbContext _db;
    private readonly QualitySettings _quality;

    public DashboardController(AppDbContext db, IOptions<QualitySettings> quality)
    {
        _db = db;
        _quality = quality.Value;
    }

    public async Task<IActionResult> Index()
    {
        var tickets = _db.Tickets.AsNoTracking();

        // Açık talep: henüz çözülmemiş ("Müşteri bekleniyor" dahil)
        var acik = tickets.Where(t => t.Status == TicketStatus.New || t.Status == TicketStatus.InProgress
                                      || t.Status == TicketStatus.WaitingForCustomer);

        // Bütün talep sayaçları TEK sorguda (koşullu toplam). Eskiden sekiz ayrı
        // COUNT çalışıyordu: toplam, ihlal, ilk yanıt ölçülen / ihlal, açık,
        // açık+atanmamış, onay bekleyen, açık+ihlal. Hepsi aynı tabloyu
        // taradığı için tek SELECT'e indirildi; sayılar aynı kalır.
        var sayim = await tickets
            .GroupBy(_ => 1)
            .Select(g => new TalepSayim
            {
                Toplam = g.Count(),
                IhlalToplam = g.Sum(t => t.IsSlaBreached ? 1 : 0),
                IlkYanitOlculen = g.Sum(t => t.FirstResponseDueAt != null ? 1 : 0),
                IlkYanitIhlal = g.Sum(t => t.IsFirstResponseBreached ? 1 : 0),
                Acik = g.Sum(t => t.Status == TicketStatus.New
                                  || t.Status == TicketStatus.InProgress
                                  || t.Status == TicketStatus.WaitingForCustomer ? 1 : 0),
                AcikAtanmamis = g.Sum(t => (t.Status == TicketStatus.New
                                            || t.Status == TicketStatus.InProgress
                                            || t.Status == TicketStatus.WaitingForCustomer)
                                           && t.AssigneeId == null ? 1 : 0),
                AcikIhlal = g.Sum(t => (t.Status == TicketStatus.New
                                        || t.Status == TicketStatus.InProgress
                                        || t.Status == TicketStatus.WaitingForCustomer)
                                       && t.IsSlaBreached ? 1 : 0),
                OnayBekleyen = g.Sum(t => t.ApprovalStatus == ApprovalStatus.Pending ? 1 : 0)
            })
            .FirstOrDefaultAsync() ?? new TalepSayim();

        var toplam = sayim.Toplam;
        var ihlalToplam = sayim.IhlalToplam;

        // İlk yanıt SLA'sı çözüm SLA'sından ayrı ölçülür
        var ilkYanitOlculen = sayim.IlkYanitOlculen;
        var ilkYanitIhlal = sayim.IlkYanitIhlal;

        // Çözüm süreleri: yalnızca iki tarih kolonu çekilir, dakika farkı bellekte
        // hesaplanır. (EF.Functions.DateDiffMinute yalnızca SQL Server'da çalıştığı
        // için entegrasyon testlerindeki SQLite veritabanında sayfa açılmıyordu.)
        var cozulmusSureler = (await tickets
                .Where(t => t.ResolvedAt != null)
                .Select(t => new { t.CreatedAt, ResolvedAt = t.ResolvedAt!.Value })
                .ToListAsync())
            .Select(t => (int)(t.ResolvedAt - t.CreatedAt).TotalMinutes)
            .ToList();

        // CSAT: eskiden bütün anket cevap satırları belleğe çekilip ortalaması
        // alınıyordu (1000 talepte ~1100 satır, tablo büyüdükçe doğrusal artar).
        // Artık ortalama SQL'de hesaplanır; boş tabloda null döner.
        var csatOrtalama = await _db.SurveyAnswers.AsNoTracking()
            .AverageAsync(a => (double?)a.Score);

        // Durum ve kategori kırılımları: tek GROUP BY
        var durumSayilari = await tickets
            .GroupBy(t => t.Status)
            .Select(g => new { Durum = g.Key, Adet = g.Count() })
            .ToDictionaryAsync(x => x.Durum, x => x.Adet);

        var kategoriSayilari = await tickets
            .GroupBy(t => t.CategoryId)
            .Select(g => new { Id = g.Key, Adet = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Adet);

        var kategoriler = await _db.Categories.AsNoTracking()
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();

        // Günlük grafik: yalnızca pencereye düşen iki tarih kolonu çekilir,
        // yerel güne çevirme bellekte yapılır (UTC->yerel SQL'e çevrilemiyor)
        var bugun = AppTime.LocalToday;
        var gunler = Enumerable.Range(0, TrendDays).Select(i => bugun.AddDays(i - (TrendDays - 1))).ToList();
        var pencereBaslangic = AppTime.ToUtc(gunler[0]);

        var tarihler = await tickets
            .Where(t => t.CreatedAt >= pencereBaslangic || (t.ResolvedAt != null && t.ResolvedAt >= pencereBaslangic))
            .Select(t => new { t.CreatedAt, t.ResolvedAt })
            .ToListAsync();

        var acilanGunler = tarihler
            .GroupBy(t => AppTime.ToLocal(t.CreatedAt).Date)
            .ToDictionary(g => g.Key, g => g.Count());
        var cozulenGunler = tarihler
            .Where(t => t.ResolvedAt != null)
            .GroupBy(t => AppTime.ToLocal(t.ResolvedAt!.Value).Date)
            .ToDictionary(g => g.Key, g => g.Count());

        var simdi = AppTime.UtcNow;

        // Açık ve termini geçmiş uygunsuzluk: iki COUNT yerine tek sorgu
        var ncSayim = await _db.Nonconformities.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new NcSayim
            {
                Acik = g.Sum(n => n.Status != NonconformityStatus.Closed ? 1 : 0),
                Geciken = g.Sum(n => n.Status != NonconformityStatus.Closed
                                     && n.DueAt != null && n.DueAt < simdi ? 1 : 0)
            })
            .FirstOrDefaultAsync() ?? new NcSayim();

        var vm = new DashboardVm
        {
            Total = toplam,
            Open = sayim.Acik,
            Unassigned = sayim.AcikAtanmamis,
            PendingApproval = sayim.OnayBekleyen,
            Breached = sayim.AcikIhlal,
            SlaRate = toplam == 0 ? 100 : Math.Round(100.0 * (toplam - ihlalToplam) / toplam, 1),
            FirstResponseSlaRate = ilkYanitOlculen == 0 ? 100
                : Math.Round(100.0 * (ilkYanitOlculen - ilkYanitIhlal) / ilkYanitOlculen, 1),
            FirstResponseBreached = ilkYanitIhlal,
            Mttr = cozulmusSureler.Count == 0 ? 0 : Math.Round(cozulmusSureler.Average() / 60.0, 1),
            Csat = csatOrtalama == null ? 0 : Math.Round(csatOrtalama.Value, 2),

            StatusLabels = Enum.GetValues<TicketStatus>().Select(Ui.StatusText).ToArray(),
            StatusCounts = Enum.GetValues<TicketStatus>()
                .Select(s => durumSayilari.TryGetValue(s, out var n) ? n : 0).ToArray(),
            CategoryLabels = kategoriler.Select(c => c.Name).ToArray(),
            CategoryCounts = kategoriler
                .Select(c => kategoriSayilari.TryGetValue(c.Id, out var n) ? n : 0).ToArray(),
            DayLabels = gunler.Select(d => d.ToString("dd.MM")).ToArray(),
            DayCreated = gunler.Select(d => acilanGunler.TryGetValue(d, out var n) ? n : 0).ToArray(),
            DayResolved = gunler.Select(d => cozulenGunler.TryGetValue(d, out var n) ? n : 0).ToArray(),

            // Yan paneller: yalnızca ilk beş kayıt çekilir
            Approvals = await tickets
                .Where(t => t.ApprovalStatus == ApprovalStatus.Pending)
                .OrderBy(t => t.CreatedAt).Take(ListSize).ToListAsync(),
            UnassignedList = await acik
                .Where(t => t.AssigneeId == null)
                .Include(t => t.Category)!.ThenInclude(c => c!.Parent)
                .OrderBy(t => t.SlaDueAt).Take(ListSize).ToListAsync(),
            BreachedList = await acik
                .Where(t => t.IsSlaBreached)
                .Include(t => t.Assignee)
                .OrderBy(t => t.SlaDueAt).Take(ListSize).ToListAsync(),
            LatestSurveys = await _db.SurveyResponses.AsNoTracking()
                .Include(r => r.Ticket).Include(r => r.Answers)
                .OrderByDescending(r => r.CreatedAt).Take(ListSize).ToListAsync(),

            // Dönemsel ölçüm (md. 9.1.1): son 6 ayın dondurulmuş göstergeleri.
            // Eskiden yeniye sıralanır ki panelde aylar soldan sağa / yukarıdan
            // aşağıya takvim sırasında okunsun.
            MonthlyKpi = (await _db.KpiSnapshots.AsNoTracking()
                .Where(k => k.Period == KpiPeriod.Monthly && k.DepartmentId == null)
                .OrderByDescending(k => k.PeriodStart).Take(6).ToListAsync())
                .OrderBy(k => k.PeriodStart).ToList(),
            LowCsatThreshold = _quality.LowSatisfactionThreshold,
            OpenNonconformities = ncSayim.Acik,
            OverdueNonconformities = ncSayim.Geciken,
            MissingPhoneUsers = await _db.Users.CountAsync(u =>
                u.IsActive && (u.PhoneNumber == null || u.PhoneNumber == ""))
        };

        return View(vm);
    }

    // Panelin sayaçları için tek sorgu sonuçları. EF bunları SUM(CASE WHEN ...)
    // olarak çevirir; her alan ayrı bir COUNT sorgusu olmaktan çıkar.
    private sealed class TalepSayim
    {
        public int Toplam { get; set; }
        public int IhlalToplam { get; set; }
        public int IlkYanitOlculen { get; set; }
        public int IlkYanitIhlal { get; set; }
        public int Acik { get; set; }
        public int AcikAtanmamis { get; set; }
        public int AcikIhlal { get; set; }
        public int OnayBekleyen { get; set; }
    }

    private sealed class NcSayim
    {
        public int Acik { get; set; }
        public int Geciken { get; set; }
    }

    // Aylık KPI özeti CSV (Excel uyumlu). Varsayılan: kurum geneli, son 24 ay.
    [HttpGet]
    public async Task<IActionResult> ExportMonthlyKpiCsv(int? departmentId = null, int months = MonthlyKpiCsv.DefaultMonths)
    {
        months = Math.Clamp(months, 1, 120);

        var query = _db.KpiSnapshots.AsNoTracking()
            .Include(k => k.Department)
            .Where(k => k.Period == KpiPeriod.Monthly && k.DepartmentId == departmentId);

        var snaps = await query
            .OrderByDescending(k => k.PeriodStart)
            .Take(months)
            .ToListAsync();

        snaps = snaps.OrderBy(k => k.PeriodStart).ToList();

        var csv = MonthlyKpiCsv.Build(snaps.Select(MonthlyKpiCsv.From));
        var stamp = AppTime.ToLocal(AppTime.UtcNow).ToString("yyyyMMdd");
        var scope = departmentId == null ? "kurum" : $"birim-{departmentId}";
        return File(TicketListCsv.ToUtf8BomBytes(csv), "text/csv; charset=utf-8",
            $"kpi-aylik-{scope}-{stamp}.csv");
    }
}
