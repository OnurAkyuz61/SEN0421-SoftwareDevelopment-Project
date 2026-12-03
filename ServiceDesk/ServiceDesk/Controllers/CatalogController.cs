using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using ServiceDesk.Filters;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Controllers;

// YÖNETİM: Kategori, birim ve ekip yönetimi.
// Bunlar enum değil tablo olduğu için yeni kayıt eklemek kod değişikliği
// gerektirmez; bu ekran olmadan ise veritabanına elle yazmak gerekirdi.
// Kayıtlar silinmez, pasifleştirilir: geçmiş talepler bağlı kalır.
//
// İsimler benzersizdir (kural CatalogRules'ta). Kontrol iki katlı: önce burada
// anlaşılır bir mesajla, ardından veritabanındaki benzersiz indeksle; iki
// yönetici aynı anda aynı adı kaydederse ikincisi indekse takılır ve yine
// aynı mesajı görür.
//
// Her başarılı kayıt AuditAction.CatalogChanged olarak denetime yazılır
// (ISO 9001 md. 7.5.3 — katalog değişikliklerinin izlenebilirliği).
[AuthorizeRole(UserRole.Admin)]
public class CatalogController : Controller
{
    private readonly AppDbContext _db;
    private readonly CurrentUser _current;
    private readonly AuditService _audit;

    public CatalogController(AppDbContext db, CurrentUser current, AuditService audit)
    {
        _db = db;
        _current = current;
        _audit = audit;
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.Departments = await _db.Departments.AsNoTracking()
            .Include(d => d.BusinessCalendar)
            .OrderBy(d => d.Name).ToListAsync();
        ViewBag.Calendars = await _db.BusinessCalendars.AsNoTracking()
            .OrderBy(c => c.Name).ToListAsync();
        ViewBag.Teams = await _db.Teams.AsNoTracking()
            .Include(t => t.Department).Include(t => t.LeadUser)
            .OrderBy(t => t.Name).ToListAsync();

        // Ekip lideri adayları: yalnızca aktif destek personeli ve yöneticiler
        ViewBag.LeadCandidates = await _db.Users.AsNoTracking()
            .Where(u => u.IsActive && (u.Role == UserRole.Agent || u.Role == UserRole.Admin))
            .OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
            .ToListAsync();

        // Her kategoride kaç talep var: pasifleştirmenin etkisi görünsün
        ViewBag.TicketCounts = await _db.Tickets.AsNoTracking()
            .GroupBy(t => t.CategoryId)
            .Select(g => new { Id = g.Key, Adet = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Adet);

        // Ekip başına açık talep: kota sütununda "3/10" gösterimi için
        ViewBag.TeamOpenCounts = await _db.Tickets.AsNoTracking()
            .Where(t => t.AssignedTeamId != null
                && (t.Status == TicketStatus.New
                    || t.Status == TicketStatus.InProgress
                    || t.Status == TicketStatus.WaitingForCustomer))
            .GroupBy(t => t.AssignedTeamId!.Value)
            .Select(g => new { Id = g.Key, Adet = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Adet);

        ViewBag.ServiceItems = await _db.ServiceItems.AsNoTracking()
            .Include(s => s.Category).Include(s => s.DefaultTeam)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .ToListAsync();

        var kategoriler = await _db.Categories.AsNoTracking()
            .Include(c => c.DefaultTeam)
            .Include(c => c.Parent)
            .ToListAsync();

        return View(CatalogRules.OrderByHierarchy(kategoriler, c => c.Id, c => c.ParentId,
            c => c.SortOrder, c => c.Name));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveCategory(int id, string? name, int? parentId,
                                                  int? defaultTeamId, Priority? defaultPriority,
                                                  int sortOrder, bool isActive)
    {
        name = CatalogRules.NormalizeName(name);
        if (NameError("Kategori", name) is { } hata) return Fail(hata);

        var mevcut = await _db.Categories.AsNoTracking()
            .Select(c => new { c.Id, c.Name, c.IsActive, c.ParentId }).ToListAsync();
        if (CatalogRules.FindDuplicate(mevcut, c => c.Id, c => c.Name, name, id) is { } ayni)
            return Fail(DuplicateMessage("kategori", ayni.Name, ayni.IsActive));

        if (parentId is 0) parentId = null;
        var parentMap = mevcut.ToDictionary(c => c.Id, c => c.ParentId);
        if (CatalogRules.ParentError(id, parentId, parentMap) is { } parentHata)
            return Fail(parentHata);

        if (defaultTeamId != null && !await _db.Teams.AnyAsync(t => t.Id == defaultTeamId))
            return Fail("Geçerli bir varsayılan ekip seçin.");

        if (defaultPriority != null && !Enum.IsDefined(typeof(Priority), defaultPriority.Value))
            return Fail("Geçerli bir varsayılan öncelik seçin.");

        var kategori = id > 0 ? await _db.Categories.FirstOrDefaultAsync(c => c.Id == id) : null;
        if (id > 0 && kategori == null) return NotFound();

        var isNew = kategori == null;
        if (isNew)
        {
            kategori = new Category();
            _db.Categories.Add(kategori);
        }

        kategori!.Name = name;
        kategori.ParentId = parentId;
        kategori.DefaultTeamId = defaultTeamId;
        kategori.DefaultPriority = defaultPriority;
        kategori.SortOrder = sortOrder;
        kategori.IsActive = isActive;

        return await SaveAsync(kategori.Name, "kategori", isNew, isActive);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDepartment(int id, string? name, bool isActive, int? businessCalendarId)
    {
        name = CatalogRules.NormalizeName(name);
        if (NameError("Birim", name) is { } hata) return Fail(hata);

        var mevcut = await _db.Departments.AsNoTracking().Select(d => new { d.Id, d.Name, d.IsActive }).ToListAsync();
        if (CatalogRules.FindDuplicate(mevcut, d => d.Id, d => d.Name, name, id) is { } ayni)
            return Fail(DuplicateMessage("birim", ayni.Name, ayni.IsActive));

        // Boş = birim SLA politikasının takvimine döner (TicketSlaService)
        if (businessCalendarId is 0) businessCalendarId = null;
        if (businessCalendarId != null &&
            !await _db.BusinessCalendars.AnyAsync(c => c.Id == businessCalendarId))
            return Fail("Geçerli bir mesai takvimi seçin.");

        var birim = id > 0 ? await _db.Departments.FirstOrDefaultAsync(d => d.Id == id) : null;
        if (id > 0 && birim == null) return NotFound();

        var isNew = birim == null;
        if (isNew)
        {
            birim = new Department();
            _db.Departments.Add(birim);
        }

        birim!.Name = name;
        birim.IsActive = isActive;
        birim.BusinessCalendarId = businessCalendarId;

        return await SaveAsync(birim.Name, "birim", isNew, isActive);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTeam(int id, string? name, int departmentId, int? leadUserId, bool isActive,
                                              bool roundRobin = false, int? maxOpenTickets = null)
    {
        name = CatalogRules.NormalizeName(name);
        if (NameError("Ekip", name) is { } hata) return Fail(hata);

        var mevcut = await _db.Teams.AsNoTracking().Select(t => new { t.Id, t.Name, t.IsActive }).ToListAsync();
        if (CatalogRules.FindDuplicate(mevcut, t => t.Id, t => t.Name, name, id) is { } ayni)
            return Fail(DuplicateMessage("ekip", ayni.Name, ayni.IsActive));

        if (!await _db.Departments.AnyAsync(d => d.Id == departmentId))
            return Fail("Geçerli bir birim seçin.");

        if (TeamCapacityPolicy.ValidateLimit(maxOpenTickets) is { } kotaHata)
            return Fail(kotaHata);

        var ekip = id > 0 ? await _db.Teams.FirstOrDefaultAsync(t => t.Id == id) : null;
        if (id > 0 && ekip == null) return NotFound();

        // Lider yalnızca aktif Destek veya Yönetici olabilir. Ekranda zaten
        // yalnızca bu kişiler listelenir; bu kontrol adresin doğrudan POST
        // edilmesine karşı asıl engeldir. Mevcut lider sonradan pasifleşmiş ya
        // da rolü düşürülmüşse, aynı lider tekrar gönderildiğinde de reddedilir:
        // kayıt geçersiz bir durumda bırakılmaz.
        if (leadUserId != null)
        {
            var lider = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == leadUserId);
            if (!CatalogRules.CanLeadTeam(lider))
                return Fail(lider == null
                    ? "Seçilen ekip lideri bulunamadı."
                    : $"{lider.FullName} ekip lideri olamaz: ekip lideri yalnızca aktif Destek veya Yönetici rolündeki bir kişi olabilir.");
        }

        var isNew = ekip == null;
        if (isNew)
        {
            ekip = new Team();
            _db.Teams.Add(ekip);
        }

        ekip!.Name = name;
        ekip.DepartmentId = departmentId;
        ekip.LeadUserId = leadUserId;
        ekip.IsActive = isActive;
        ekip.RoundRobinEnabled = roundRobin;   // yeni talepler ekipte sırayla otomatik atanır
        ekip.MaxOpenTickets = maxOpenTickets;  // null = sınırsız açık talep

        return await SaveAsync(ekip.Name, "ekip", isNew, isActive);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveServiceItem(int id, string? name, string? code, string? description,
                                                     int categoryId, int? defaultTeamId, Priority? defaultPriority,
                                                     TicketType? defaultType, int sortOrder, bool isActive)
    {
        name = CatalogRules.NormalizeName(name);
        if (NameError("Hizmet", name) is { } hata) return Fail(hata);

        code = CatalogRules.NormalizeCode(code);
        if (code != null && code.Length > CatalogRules.MaxCodeLength)
            return Fail($"Hizmet kodu en fazla {CatalogRules.MaxCodeLength} karakter olabilir.");

        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description != null && description.Length > CatalogRules.MaxDescriptionLength)
            return Fail($"Hizmet açıklaması en fazla {CatalogRules.MaxDescriptionLength} karakter olabilir.");

        var mevcut = await _db.ServiceItems.AsNoTracking()
            .Select(s => new { s.Id, s.Name, s.Code, s.IsActive }).ToListAsync();
        if (CatalogRules.FindDuplicate(mevcut, s => s.Id, s => s.Name, name, id) is { } ayni)
            return Fail(DuplicateMessage("hizmet", ayni.Name, ayni.IsActive));

        if (code != null && mevcut.Any(s => s.Id != id && s.Code != null
                && string.Equals(s.Code, code, StringComparison.OrdinalIgnoreCase)))
            return Fail($"\"{code}\" kodu başka bir hizmette kullanılıyor.");

        if (!await _db.Categories.AnyAsync(c => c.Id == categoryId))
            return Fail("Geçerli bir kategori seçin.");

        if (defaultTeamId != null && !await _db.Teams.AnyAsync(t => t.Id == defaultTeamId))
            return Fail("Geçerli bir varsayılan ekip seçin.");

        if (defaultPriority != null && !Enum.IsDefined(typeof(Priority), defaultPriority.Value))
            return Fail("Geçerli bir varsayılan öncelik seçin.");

        if (defaultType != null && !Enum.IsDefined(typeof(TicketType), defaultType.Value))
            return Fail("Geçerli bir varsayılan talep türü seçin.");

        var oge = id > 0 ? await _db.ServiceItems.FirstOrDefaultAsync(s => s.Id == id) : null;
        if (id > 0 && oge == null) return NotFound();

        var isNew = oge == null;
        if (isNew)
        {
            oge = new ServiceItem();
            _db.ServiceItems.Add(oge);
        }

        oge!.Name = name;
        oge.Code = code;
        oge.Description = description;
        oge.CategoryId = categoryId;
        oge.DefaultTeamId = defaultTeamId;
        oge.DefaultPriority = defaultPriority;
        oge.DefaultType = defaultType;
        oge.SortOrder = sortOrder;
        oge.IsActive = isActive;

        return await SaveAsync(oge.Name, "hizmet", isNew, isActive);
    }

    // ───── Yardımcılar ───────────────────────────────────────────────────

    private static string? NameError(string tur, string name) =>
        name.Length == 0 ? $"{tur} adı boş olamaz."
        : name.Length > CatalogRules.MaxNameLength ? $"{tur} adı en fazla {CatalogRules.MaxNameLength} karakter olabilir."
        : null;

    private static string DuplicateMessage(string tur, string mevcutAd, bool aktif) =>
        aktif
            ? $"\"{mevcutAd}\" adında bir {tur} zaten var. Aynı isimde ikinci bir {tur} eklenemez."
            : $"\"{mevcutAd}\" adında pasif bir {tur} zaten var. Yeni kayıt açmak yerine onu yeniden aktifleştirin.";

    private IActionResult Fail(string message)
    {
        TempData["Err"] = message;
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> SaveAsync(string name, string tur, bool isNew, bool isActive)
    {
        var me = _current.User!;
        var islem = isNew ? "oluşturuldu" : "güncellendi";
        var durum = isActive ? "aktif" : "pasif";
        _audit.Queue(AuditAction.CatalogChanged, me.Id, me.Email,
            detail: $"{tur} \"{name}\" {islem} ({durum})");

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (AppDbContext.IsUniqueViolation(ex))
        {
            // Kontrolden sonra, kayıttan önce başka bir yönetici aynı adı kaydetti.
            // Denetim kaydı da henüz yazılmadığı için (aynı SaveChanges) iz bırakılmaz.
            return Fail($"\"{name}\" adında bir {tur} zaten var. Aynı isimde ikinci bir {tur} eklenemez.");
        }

        TempData["Ok"] = $"\"{name}\" kaydedildi.";
        return RedirectToAction(nameof(Index));
    }
}
