using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using ServiceDesk.Filters;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Controllers;

// SLA politikaları yönetim ekranı (yalnızca Admin).
// JSON API: SlaAdminController (api/sla/policies*). Güncelleme kaydı ezmez:
// eski sürüm EffectiveTo ile kapanır, yeni sürüm açılır; mevcut talepler
// bağlı oldukları sürümle ölçülmeye devam eder.
[AuthorizeRole(UserRole.Admin)]
public class SlaPoliciesController : Controller
{
    private const int MaxMinutes = 365 * 24 * 60;

    private readonly AppDbContext _db;
    public SlaPoliciesController(AppDbContext db) => _db = db;

    // all=false: yürürlükteki aktif sürümler; all=true: tüm sürümler
    public async Task<IActionResult> Index(bool all = false)
    {
        var now = AppTime.UtcNow;
        IQueryable<SlaPolicy> q = _db.SlaPolicies.AsNoTracking().Include(p => p.BusinessCalendar);
        if (!all) q = q.Where(p => p.IsActive && (p.EffectiveTo == null || p.EffectiveTo > now));

        var list = await q
            .OrderBy(p => p.Priority).ThenBy(p => p.Name).ThenByDescending(p => p.Version)
            .ToListAsync();

        ViewBag.ShowAll = all;
        return View(list);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        await LoadCalendarsAsync();
        if (id == null)
        {
            return View(new SlaPolicy
            {
                Priority = Priority.Medium,
                FirstResponseMinutes = 4 * 60,
                ResolutionMinutes = 24 * 60,
                WarningMinutesBefore = 120,
                BusinessHoursOnly = true,
                IsActive = true,
                Version = 1
            });
        }

        var p = await _db.SlaPolicies.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();

        var now = AppTime.UtcNow;
        if (p.EffectiveTo != null && p.EffectiveTo <= now)
        {
            TempData["Error"] = "Bu sürüm artık yürürlükte değil; güncel sürümü düzenleyin.";
            return RedirectToAction(nameof(Versions), new { id = p.Id });
        }

        return View(p);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(SlaPolicy vm)
    {
        ModelState.Remove(nameof(vm.BusinessCalendar));

        if (ValidatePolicy(vm) is { } hata)
            ModelState.AddModelError(string.Empty, hata);

        if (vm.BusinessCalendarId != null &&
            !await _db.BusinessCalendars.AnyAsync(c => c.Id == vm.BusinessCalendarId))
            ModelState.AddModelError(nameof(vm.BusinessCalendarId), "Mesai takvimi bulunamadı.");

        if (!ModelState.IsValid)
        {
            await LoadCalendarsAsync();
            return View(vm);
        }

        if (vm.Id == 0)
        {
            var p = new SlaPolicy
            {
                EffectiveFrom = AppTime.UtcNow,
                Version = 1
            };
            Fill(p, vm);
            _db.SlaPolicies.Add(p);
            await _db.SaveChangesAsync();
            TempData["Ok"] = $"\"{p.Name}\" politikası oluşturuldu.";
            return RedirectToAction(nameof(Index));
        }

        var old = await _db.SlaPolicies.FirstOrDefaultAsync(x => x.Id == vm.Id);
        if (old == null) return NotFound();

        var now = AppTime.UtcNow;
        if (old.EffectiveTo != null && old.EffectiveTo <= now)
        {
            TempData["Error"] = "Bu sürüm artık yürürlükte değil; güncel sürümü düzenleyin.";
            return RedirectToAction(nameof(Versions), new { id = old.Id });
        }

        old.EffectiveTo = now;

        var yeni = new SlaPolicy
        {
            EffectiveFrom = now,
            Version = old.Version + 1,
            RootPolicyId = old.RootPolicyId ?? old.Id
        };
        Fill(yeni, vm);
        _db.SlaPolicies.Add(yeni);
        await _db.SaveChangesAsync();

        TempData["Ok"] = $"\"{yeni.Name}\" v{yeni.Version} yayınlandı (önceki sürüm kapatıldı).";
        return RedirectToAction(nameof(Index));
    }

    // Aynı kökten gelen tüm sürümler (en yeni üstte)
    public async Task<IActionResult> Versions(int id)
    {
        var p = await _db.SlaPolicies.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();

        var root = p.RootPolicyId ?? p.Id;
        var versions = await _db.SlaPolicies.AsNoTracking()
            .Include(x => x.BusinessCalendar)
            .Where(x => x.Id == root || x.RootPolicyId == root)
            .OrderByDescending(x => x.Version)
            .ToListAsync();

        ViewBag.RootId = root;
        ViewBag.PolicyName = versions.FirstOrDefault()?.Name ?? p.Name;
        return View(versions);
    }

    // Silme yerine pasifleştirme: talepler politikaya bağlı (Restrict)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(int id)
    {
        var p = await _db.SlaPolicies.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();

        p.IsActive = false;
        p.EffectiveTo ??= AppTime.UtcNow;
        await _db.SaveChangesAsync();

        TempData["Ok"] = $"\"{p.Name}\" v{p.Version} pasifleştirildi.";
        return RedirectToAction(nameof(Index));
    }

    private string? ValidatePolicy(SlaPolicy i)
    {
        var name = i.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > 100) return "Politika adı 1–100 karakter olmalı.";
        if (!Enum.IsDefined(i.Priority)) return "Geçersiz öncelik.";
        if (i.AppliesToType != null && !Enum.IsDefined(i.AppliesToType.Value)) return "Geçersiz talep türü.";
        if (i.FirstResponseMinutes < 1 || i.FirstResponseMinutes > MaxMinutes) return "İlk yanıt süresi geçersiz.";
        if (i.ResolutionMinutes < i.FirstResponseMinutes || i.ResolutionMinutes > MaxMinutes)
            return "Çözüm süresi ilk yanıt süresinden kısa olamaz.";
        if (i.WarningMinutesBefore < 1 || i.WarningMinutesBefore > i.ResolutionMinutes)
            return "Uyarı eşiği 1 dakika ile çözüm süresi arasında olmalı.";
        return null;
    }

    private static void Fill(SlaPolicy p, SlaPolicy vm)
    {
        p.Name = vm.Name.Trim();
        p.Priority = vm.Priority;
        p.AppliesToType = vm.AppliesToType;
        p.FirstResponseMinutes = vm.FirstResponseMinutes;
        p.ResolutionMinutes = vm.ResolutionMinutes;
        p.BusinessHoursOnly = vm.BusinessHoursOnly;
        p.BusinessCalendarId = vm.BusinessHoursOnly ? vm.BusinessCalendarId : null;
        p.WarningMinutesBefore = vm.WarningMinutesBefore;
        p.IsActive = vm.IsActive;
    }

    private async Task LoadCalendarsAsync() =>
        ViewBag.Calendars = await _db.BusinessCalendars.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name })
            .ToListAsync();
}
