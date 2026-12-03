using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services.Messaging;

namespace ServiceDesk.Tests.Integration;

public sealed record TestAccount(string Email, string Phone, UserRole Role);

// ENTEGRASYON TESTİ ALTYAPISI (WebApplicationFactory).
//
// Uygulama gerçek Program.cs ile bellekte ayağa kalkar; HTTP istekleri gerçek
// middleware, filtre, controller ve view'lardan geçer. Yalnızca şunlar değişir:
//   • Veritabanı : SQL Server yerine bellekte SQLite. Her test sınıfı
//                  (IClassFixture) kendi temiz veritabanını alır.
//   • SMS        : OTP kodunu yakalayan sahte gönderici (FakeSmsSender)
//   • Arka plan servisleri (SLA monitör, kuyruk worker'ı, hatırlatma job'ları)
//                  kapalı: testin ortasında veriyi değiştirmesinler. Zaman
//                  kuralları BackgroundJobTimingTests'te ayrıca test ediliyor.
//   • İstek sınırı kapalı: aynı kullanıcı testlerde defalarca giriş yapar.
public class ServiceDeskFactory : WebApplicationFactory<Program>
{
    public const string Password = "Test.Sifre.2026";

    public static readonly TestAccount Admin = new("admin@test.local", "05321110001", UserRole.Admin);
    public static readonly TestAccount Agent = new("agent@test.local", "05321110002", UserRole.Agent);
    public static readonly TestAccount User = new("user@test.local", "05321110003", UserRole.User);
    public static readonly TestAccount OtherUser = new("user2@test.local", "05321110004", UserRole.User);

    // Bağlantı açık kaldıkça bellekteki SQLite veritabanı yaşar
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public FakeSmsSender Sms { get; } = new();

    // Davet / şifre sıfırlama bağlantıları e-postayla gidiyor: testin
    // bağlantıyı okuyabilmesi için gönderilen postalar bellekte tutulur
    public FakeEmailSender Email { get; } = new();

    // Seed'de oluşturulan kayıtlar
    public int OtherUsersTicketId { get; private set; }
    public int PublishedArticleId { get; private set; }

    static ServiceDeskFactory()
    {
        // Program.cs bazı ayarları builder.Build()'den ÖNCE okuyor (istek sınırı,
        // chatbot sağlayıcısı). O anda görünmeleri için ortam değişkeni kullanılıyor.
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable("RateLimiting__Enabled", "false");
        Environment.SetEnvironmentVariable("Chatbot__Provider", "Logging");
        // Testler uygulama klasörüne Logs/ yazmasın (dosya günlüğü HataIzlemeKoduTests'te ayrıca açılır)
        Environment.SetEnvironmentVariable("FileLogging__Enabled", "false");
    }

    public ServiceDeskFactory() => _connection.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            // EF Core 9+: AddDbContext yapılandırması (Program.cs'teki UseSqlServer)
            // ayrı bir IDbContextOptionsConfiguration olarak da kayıtlı; o da
            // silinmezse iki sağlayıcı birden kayıtlı kalır ve DbContext açılmaz.
            services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));

            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);

            services.RemoveAll<ServiceDesk.Services.IEmailSender>();
            services.AddSingleton<ServiceDesk.Services.IEmailSender>(Email);

            // Uygulamanın kendi arka plan servisleri (IHostedService) kaldırılır
            var jobs = services
                .Where(d => d.ServiceType == typeof(IHostedService)
                            && d.ImplementationType?.Assembly == typeof(Program).Assembly)
                .ToList();
            foreach (var job in jobs) services.Remove(job);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();   // HasData: SLA politikaları, kategoriler, anket şablonu ...
        Seed(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>());

        return host;
    }

    // Yönlendirmeyi izlemeyen istemci: testte yönlendirmenin kendisi sonuçtur.
    // https: oturum çerezi canlı ortam ayarında yalnızca https'te gönderilir.
    public HttpClient CreateBrowserClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri("https://localhost")
    });

    // Testten veritabanına bakmak için
    public T Query<T>(Func<AppDbContext, T> query)
    {
        using var scope = Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public int UserIdOf(TestAccount account) =>
        Query(db => db.Users.Where(u => u.Email == account.Email).Select(u => u.Id).Single());

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }

    private void Seed(AppDbContext db, IPasswordHasher<AppUser> hasher)
    {
        if (db.Users.Any()) return;

        var now = DateTime.UtcNow;

        AppUser Kullanici(TestAccount a, string ad, string soyad, int birimId, int? ekipId)
        {
            var u = new AppUser
            {
                FirstName = ad, LastName = soyad, Email = a.Email, PhoneNumber = a.Phone, Role = a.Role,
                DepartmentId = birimId, TeamId = ekipId, IsActive = true, CreatedAt = now,
                PasswordChangedAt = now, MustChangePassword = false
            };
            u.PasswordHash = hasher.HashPassword(u, Password);
            return u;
        }

        var admin = Kullanici(Admin, "Test", "Yonetici", 1, null);
        var agent = Kullanici(Agent, "Test", "Destek", 1, 1);
        var user = Kullanici(User, "Test", "Kullanici", 2, null);
        var other = Kullanici(OtherUser, "Diger", "Kullanici", 2, null);
        db.Users.AddRange(admin, agent, user, other);
        db.SaveChanges();

        // Chatbot testleri için yayındaki makale. (SQLite'ın lower() fonksiyonu
        // yalnızca ASCII harfleri küçülttüğü için eşleşecek kelimeler küçük yazıldı.)
        var makale = new KnowledgeArticle
        {
            Title = "VPN bağlantı sorunları",
            Body = "Bağlantı sık kopuyorsa: 1) vpn istemcisini yeniden başlatın 2) farklı bir ağ deneyin 3) sorun sürerse talep açın.",
            CategoryId = 4,
            AuthorId = agent.Id,
            Status = KnowledgeArticleStatus.Published,
            SubmittedById = agent.Id, SubmittedAt = now,
            ApprovedById = admin.Id, ApprovedAt = now,
            CreatedAt = now
        };
        db.KnowledgeArticles.Add(makale);

        // Yetki testleri için BAŞKA bir kullanıcının talebi
        var talep = new Ticket
        {
            Title = "Diger kullanicinin yazici arizasi",
            Description = "Yazici cikti vermiyor.",
            Type = TicketType.Incident,
            Priority = Priority.Medium,
            CategoryId = 2,
            RequesterId = other.Id,
            RequesterName = other.FullName,
            Status = TicketStatus.New,
            ApprovalStatus = ApprovalStatus.NotRequired,
            CreatedAt = now,
            SlaDueAt = now.AddDays(1)
        };
        db.Tickets.Add(talep);
        db.SaveChanges();

        talep.Number = Ui.BuildTicketNumber(talep);
        db.SaveChanges();

        OtherUsersTicketId = talep.Id;
        PublishedArticleId = makale.Id;
    }
}
