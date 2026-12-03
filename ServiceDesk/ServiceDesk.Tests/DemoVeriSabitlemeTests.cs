using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ServiceDesk.Data;
using ServiceDesk.Models;

namespace ServiceDesk.Tests;

// FİNAL DEMO VERİSİ SABİTLEME
//
// Sunumdaki senaryo (README → "Demo hesaplar" ve "Demo veritabanını
// sıfırlama" tablosu) bu veriye dayanıyor. Biri DevDataSeeder'ı değiştirip
// demo hesabı, rolü, şifresi ya da örnek veri dağılımını bozarsa bu test kırılır.
//
// Boş bir (bellekte) veritabanına, demo-sifirla script'inin yaptığı gibi,
// seed uygulanır.
public class DemoVeriSabitlemeTests : IDisposable
{
    private readonly SqliteConnection _baglanti = new("DataSource=:memory:");

    public DemoVeriSabitlemeTests() => _baglanti.Open();

    public void Dispose() => _baglanti.Dispose();

    private AppDbContext YeniDb()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_baglanti).Options);
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public async Task Demo_hesaplar_rolleri_ve_sifreleri_sunumdakiyle_ayni()
    {
        using var db = YeniDb();
        await DevDataSeeder.SeedAsync(db, NullLogger.Instance);

        var hasher = new PasswordHasher<AppUser>();
        var beklenen = new[]
        {
            ("admin@servicedesk.local", "admin123", UserRole.Admin),
            ("agent@servicedesk.local", "agent123", UserRole.Agent),
            ("user@servicedesk.local", "user123", UserRole.User),
        };

        foreach (var (eposta, sifre, rol) in beklenen)
        {
            var u = await db.Users.AsNoTracking().SingleAsync(x => x.Email == eposta);
            Assert.Equal(rol, u.Role);
            Assert.True(u.IsActive);
            Assert.False(u.MustChangePassword);                       // demo ilk girişte kilitlenmesin
            Assert.False(string.IsNullOrWhiteSpace(u.PhoneNumber));   // OTP adımı için telefon şart
            Assert.NotEqual(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(u, u.PasswordHash, sifre));
        }
    }

    [Fact]
    public async Task Varsayilan_hacim_18_talep_ve_demo_senaryolarinin_hepsini_icerir()
    {
        using var db = YeniDb();
        await DevDataSeeder.SeedAsync(db, NullLogger.Instance);

        Assert.Equal(18, await db.Tickets.IgnoreQueryFilters().CountAsync());
        Assert.All(await db.Tickets.AsNoTracking().ToListAsync(), t => Assert.False(string.IsNullOrEmpty(t.Number)));

        // Sunumda gösterilen ekranların hiçbiri boş kalmasın
        Assert.True(await db.Tickets.CountAsync(t => t.IsSlaBreached) >= 1, "SLA ihlali örneği yok");
        Assert.True(await db.Tickets.CountAsync(t => t.Type == TicketType.Change) >= 1, "Değişiklik talebi örneği yok");
        Assert.True(await db.SurveyResponses.CountAsync() >= 1, "Anket örneği yok");
        Assert.True(await db.Nonconformities.CountAsync() >= 1, "Uygunsuzluk örneği yok");
        Assert.True(await db.KnowledgeArticles.CountAsync() >= 1, "Bilgi bankası makalesi yok");
        Assert.True(await db.Tickets.CountAsync(t => t.Status == TicketStatus.New) >= 1, "Yeni talep örneği yok");
        Assert.True(await db.Tickets.CountAsync(t => t.Status == TicketStatus.Resolved || t.Status == TicketStatus.Closed) >= 1,
            "Çözülmüş talep örneği yok");
    }

    [Fact]
    public async Task Seed_ikinci_kez_calisinca_veri_cogalmaz()
    {
        using var db = YeniDb();
        await DevDataSeeder.SeedAsync(db, NullLogger.Instance);
        var talep = await db.Tickets.IgnoreQueryFilters().CountAsync();
        var kullanici = await db.Users.CountAsync();

        await DevDataSeeder.SeedAsync(db, NullLogger.Instance);

        Assert.Equal(talep, await db.Tickets.IgnoreQueryFilters().CountAsync());
        Assert.Equal(kullanici, await db.Users.CountAsync());
    }
}
