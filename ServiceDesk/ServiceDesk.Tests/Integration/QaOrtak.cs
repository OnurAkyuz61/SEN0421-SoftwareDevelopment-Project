using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Data;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// HAFTALIK QA / SMOKE TESTLERİNİN ORTAK YARDIMCILARI (SDS bug-bash haftası)
//
// Kilit, şifre süresi, eşzamanlı oturum gibi senaryolar hesabın durumunu
// değiştirir. Fabrikadaki ortak hesaplar (Admin, Agent, User, OtherUser)
// diğer testlerde de kullanıldığı için bu senaryolar her seferinde KENDİ
// hesabını açar: test sırası değişse de birbirini bozmaz.
public static class QaOrtak
{
    private static int _sayac = Random.Shared.Next(100_000, 900_000);

    public static string Ek() => Guid.NewGuid().ToString("N")[..6];

    // 11 haneli, testler arasında çakışmayan cep numarası (05xx xxx xx xx)
    public static string YeniTelefon() =>
        "0539" + Interlocked.Increment(ref _sayac).ToString("D7");

    // Veritabanına doğrudan aktif bir hesap ekler; şifre ServiceDeskFactory.Password
    public static TestAccount YeniHesap(ServiceDeskFactory f, UserRole rol,
        bool ilkGirisSifreDegistir = false, DateTime? sifreDegisim = null, string? ad = null)
    {
        var hesap = new TestAccount($"qa{Ek()}@test.local", YeniTelefon(), rol);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
        var now = DateTime.UtcNow;

        var u = new AppUser
        {
            FirstName = ad ?? "Qa",
            LastName = rol.ToString(),
            Email = hesap.Email,
            PhoneNumber = hesap.Phone,
            Role = rol,
            DepartmentId = rol == UserRole.User ? 2 : 1,
            TeamId = rol == UserRole.User ? null : 1,
            IsActive = true,
            CreatedAt = now,
            PasswordChangedAt = sifreDegisim ?? now,
            MustChangePassword = ilkGirisSifreDegistir
        };
        u.PasswordHash = hasher.HashPassword(u, ServiceDeskFactory.Password);
        db.Users.Add(u);
        db.SaveChanges();

        return hesap;
    }

    public static void Isle(ServiceDeskFactory f, Action<AppDbContext> islem)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        islem(db);
        db.SaveChanges();
    }

    // Veritabanına doğrudan talep ekler (SLA / eskalasyon senaryoları için)
    public static (int Id, string Number) YeniTalep(ServiceDeskFactory f, string baslik,
        int talepEdenId, DateTime slaBitis, int? atananId = null, int? ekipId = null,
        Priority oncelik = Priority.Medium, DateTime? acilis = null)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var talepEden = db.Users.Single(u => u.Id == talepEdenId);

        var t = new Ticket
        {
            Title = baslik,
            Description = "QA smoke senaryosu için oluşturuldu.",
            Type = TicketType.Incident,
            Priority = oncelik,
            CategoryId = 2,
            RequesterId = talepEden.Id,
            RequesterName = talepEden.FullName,
            AssigneeId = atananId,
            AssignedTeamId = ekipId,
            Status = atananId == null ? TicketStatus.New : TicketStatus.InProgress,
            ApprovalStatus = ApprovalStatus.NotRequired,
            CreatedAt = acilis ?? slaBitis.AddHours(-24),
            SlaDueAt = slaBitis
        };
        db.Tickets.Add(t);
        db.SaveChanges();

        t.Number = Ui.BuildTicketNumber(t);
        db.SaveChanges();
        return (t.Id, t.Number!);
    }

    public static string Ham(HttpResponseMessage r) => r.Content.ReadAsStringAsync().GetAwaiter().GetResult();

    public static string Cozulmus(HttpResponseMessage r) => WebUtility.HtmlDecode(Ham(r));

    // Yönlendirme başlığının tam hâli (Location() yalnızca yolu döner)
    public static string Hedef(HttpResponseMessage r) => r.Headers.Location?.OriginalString ?? "";
}
