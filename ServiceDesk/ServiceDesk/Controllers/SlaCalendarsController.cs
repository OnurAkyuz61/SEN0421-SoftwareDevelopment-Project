using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using ServiceDesk.Filters;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Controllers;

// Mesai takvimi ve resmî tatil yönetimi (yalnızca Admin).
// JSON API: SlaAdminController (api/sla/calendars*, holidays*).
// Takvim değişikliği yalnızca bundan sonra hesaplanan SLA hedeflerini etkiler.
[AuthorizeRole(UserRole.Admin)]
public class SlaCalendarsController : Controller
{
    private static readonly string[] GunAdlari =
        { "", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };

    private readonly AppDbContext _db;
    public SlaCalendarsController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var list = await _db.BusinessCalendars.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CalendarListItem(
                c.Id, c.Name, c.WorkStartMinutes, c.WorkEndMinutes, c.WorkDays, c.Holidays.Count))
            .ToListAsync();
        return View(list);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
        {
            return View(new CalendarEditVm
            {
                WorkStart = "09:00",
                WorkEnd = "18:00",
                SelectedDays = new[] { 1, 2, 3, 4, 5 }
            });
        }

        var c = await _db.BusinessCalendars.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        return View(ToVm(c));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(CalendarEditVm vm)
    {
        var (start, end, days, hata) = ParseCalendar(vm);
        if (hata != null) ModelState.AddModelError(string.Empty, hata);

        if (!ModelState.IsValid) return View(vm);

        BusinessCalendar c;
        if (vm.Id == 0)
        {
            c = new BusinessCalendar();
            _db.BusinessCalendars.Add(c);
        }
        else
        {
            var existing = await _db.BusinessCalendars.FirstOrDefaultAsync(x => x.Id == vm.Id);
            if (existing == null) return NotFound();
            c = existing;
        }

        c.Name = vm.Name!.Trim();
        c.WorkStartMinutes = start;
        c.WorkEndMinutes = end;
        c.WorkDays = days;
        await _db.SaveChangesAsync();

        TempData["Ok"] = $"\"{c.Name}\" takvimi kaydedildi.";
        return RedirectToAction(nameof(Holidays), new { id = c.Id });
    }

    // Tatil listesi + ekleme formu
    public async Task<IActionResult> Holidays(int id, int? year = null)
    {
        var c = await _db.BusinessCalendars.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();

        var yil = year ?? AppTime.LocalToday.Year;
        var holidays = await _db.Holidays.AsNoTracking()
            .Where(h => h.BusinessCalendarId == id && h.Date.Year == yil)
            .OrderBy(h => h.Date)
            .ToListAsync();

        ViewBag.Calendar = c;
        ViewBag.Year = yil;
        ViewBag.Years = await _db.Holidays.AsNoTracking()
            .Where(h => h.BusinessCalendarId == id)
            .Select(h => h.Date.Year)
            .Distinct()
            .OrderByDescending(y => y)
            .ToListAsync();
        if (!((List<int>)ViewBag.Years).Contains(yil))
            ((List<int>)ViewBag.Years).Insert(0, yil);

        return View(holidays);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddHoliday(int id, DateTime date, string? name)
    {
        if (!await _db.BusinessCalendars.AnyAsync(c => c.Id == id)) return NotFound();

        var ad = name?.Trim() ?? "";
        if (ad.Length == 0 || ad.Length > 100)
        {
            TempData["Error"] = "Tatil adı 1–100 karakter olmalı.";
            return RedirectToAction(nameof(Holidays), new { id, year = date.Year });
        }
        if (date == default)
        {
            TempData["Error"] = "Geçerli bir tarih girin.";
            return RedirectToAction(nameof(Holidays), new { id });
        }

        var gun = date.Date;
        if (await _db.Holidays.AnyAsync(h => h.BusinessCalendarId == id && h.Date == gun))
        {
            TempData["Error"] = "Bu tarihte zaten bir tatil tanımlı.";
            return RedirectToAction(nameof(Holidays), new { id, year = gun.Year });
        }

        _db.Holidays.Add(new Holiday { BusinessCalendarId = id, Date = gun, Name = ad });
        await _db.SaveChangesAsync();
        TempData["Ok"] = $"\"{ad}\" eklendi.";
        return RedirectToAction(nameof(Holidays), new { id, year = gun.Year });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteHoliday(int id, int holidayId, int? year = null)
    {
        var h = await _db.Holidays.FirstOrDefaultAsync(x => x.Id == holidayId && x.BusinessCalendarId == id);
        if (h == null) return NotFound();

        var yil = year ?? h.Date.Year;
        _db.Holidays.Remove(h);
        await _db.SaveChangesAsync();
        TempData["Ok"] = $"\"{h.Name}\" silindi.";
        return RedirectToAction(nameof(Holidays), new { id, year = yil });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await _db.BusinessCalendars.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();

        if (await _db.SlaPolicies.AnyAsync(p => p.BusinessCalendarId == id)
            || await _db.Departments.AnyAsync(d => d.BusinessCalendarId == id))
        {
            TempData["Error"] = "Takvim bir SLA politikasında veya birimde kullanılıyor; önce bağlantıyı kaldırın.";
            return RedirectToAction(nameof(Index));
        }

        _db.BusinessCalendars.Remove(c);
        await _db.SaveChangesAsync();
        TempData["Ok"] = $"\"{c.Name}\" silindi.";
        return RedirectToAction(nameof(Index));
    }

    public static string WorkDaysText(string workDays)
    {
        var parts = workDays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => int.TryParse(p, out var d) && d is >= 1 and <= 7 ? GunAdlari[d] : p);
        return string.Join(", ", parts);
    }

    public static string ClockText(int minutesFromMidnight)
    {
        var h = Math.Clamp(minutesFromMidnight, 0, 24 * 60) / 60;
        var m = Math.Clamp(minutesFromMidnight, 0, 24 * 60) % 60;
        return $"{h:D2}:{m:D2}";
    }

    private static CalendarEditVm ToVm(BusinessCalendar c)
    {
        var selected = c.WorkDays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => int.TryParse(p, out var d) ? d : 0)
            .Where(d => d is >= 1 and <= 7)
            .ToArray();
        return new CalendarEditVm
        {
            Id = c.Id,
            Name = c.Name,
            WorkStart = ClockText(c.WorkStartMinutes),
            WorkEnd = ClockText(c.WorkEndMinutes),
            SelectedDays = selected
        };
    }

    private static (int Start, int End, string Days, string? Error) ParseCalendar(CalendarEditVm vm)
    {
        var name = vm.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > 100)
            return (0, 0, "", "Takvim adı 1–100 karakter olmalı.");

        if (!TryParseClock(vm.WorkStart, out var start) || !TryParseClock(vm.WorkEnd, out var end))
            return (0, 0, "", "Mesai saatleri HH:mm formatında olmalı.");
        if (start >= end)
            return (0, 0, "", "Mesai başlangıcı bitişten önce olmalı.");

        var days = new SortedSet<int>();
        foreach (var d in vm.SelectedDays ?? Array.Empty<int>())
        {
            if (d is < 1 or > 7) return (0, 0, "", "Çalışma günleri 1–7 arası olmalı.");
            days.Add(d);
        }
        if (days.Count == 0) return (0, 0, "", "En az bir çalışma günü seçin.");

        return (start, end, string.Join(",", days), null);
    }

    private static bool TryParseClock(string? text, out int minutes)
    {
        minutes = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Split(':');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m)) return false;
        if (h is < 0 or > 23 || m is < 0 or > 59) return false;
        minutes = h * 60 + m;
        return true;
    }

    public record CalendarListItem(
        int Id, string Name, int WorkStartMinutes, int WorkEndMinutes, string WorkDays, int HolidayCount);

    public class CalendarEditVm
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? WorkStart { get; set; }
        public string? WorkEnd { get; set; }
        // ISO gün numaraları: 1 = Pazartesi … 7 = Pazar
        public int[]? SelectedDays { get; set; }
    }
}
