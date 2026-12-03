using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// ESKALASYON SMOKE TESTLERİ (haftalık görev listesi)
//
//   ✓ SlaMonitorService ile otomatik eskalasyon: SLA aşılan talep ihlal
//     işaretlenir, gecikmeye göre kural seviyeleri uygulanır, ilgililere
//     bildirim gider
//   ✓ Manuel eskalasyon: gerekçe zorunlu, kayıt "manuel" düşer
//   ✓ Eskalasyon kuralları ekranı ve eskalasyon raporu (+ CSV)
//
// Seed kuralları (AppDbContext.HasData):
//   Seviye 1 — ihlal anında (0 dk)   → Destek rolü
//   Seviye 2 — 120 dk gecikmede      → Yönetici rolü
public class EskalasyonSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public EskalasyonSmokeTests(ServiceDeskFactory factory) => _f = factory;

    // Arka plan job'ının bir turu (testte zamanlayıcı kapalı)
    private Task SlaTuruAsync() =>
        new SlaMonitorService(_f.Services.GetRequiredService<IServiceScopeFactory>(),
                              NullLogger<SlaMonitorService>.Instance).RunOnceAsync();

    private Ticket Talep(int id) => _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id));

    private List<EscalationRecord> Kayitlar(int id) =>
        _f.Query(db => db.EscalationRecords.AsNoTracking().Where(e => e.TicketId == id).OrderBy(e => e.Level).ToList());

    [Fact]
    public async Task Sla_asilan_talep_otomatik_eskale_edilir_ve_bildirim_gider()
    {
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        var userId = _f.UserIdOf(ServiceDeskFactory.User);

        // 3 saat önce dolmuş SLA: iki kuralın da (0 dk, 120 dk) zamanı gelmiş
        var (id, no) = QaOrtak.YeniTalep(_f, $"Oto eskalasyon {QaOrtak.Ek()}", userId,
            slaBitis: DateTime.UtcNow.AddHours(-3), atananId: agentId, ekipId: 1, oncelik: Priority.Medium);

        await SlaTuruAsync();

        var t = Talep(id);
        Assert.True(t.IsSlaBreached);
        Assert.NotNull(t.SlaBreachedAt);
        Assert.True(t.IsEscalated);
        Assert.True(t.EscalationLevel >= 2, $"Seviye {t.EscalationLevel}");

        var kayitlar = Kayitlar(id);
        Assert.Contains(kayitlar, e => e.Level == 1 && !e.IsManual);
        Assert.Contains(kayitlar, e => e.Level == 2 && !e.IsManual);
        Assert.All(kayitlar, e => Assert.True(e.MinutesOverdue >= 170));

        // Kural "önceliği artır" diyorsa öncelik yükseldi
        Assert.True(t.Priority > Priority.Medium);

        // SLA ihlali bildirimi (uygulama içi, kilitli kanal) talep sahibine / atanana düştü
        Assert.True(_f.Query(db => db.Notifications.Any(n => n.TicketId == id
            && n.Type == NotificationType.SlaBreach && n.Channel == NotificationChannel.InApp)));
        Assert.True(_f.Query(db => db.Notifications.Any(n => n.TicketId == id
            && n.Type == NotificationType.Escalation)));

        // Aynı tur tekrar çalışınca aynı seviyeler yeniden uygulanmaz
        var sayi = kayitlar.Count;
        await SlaTuruAsync();
        Assert.Equal(sayi, Kayitlar(id).Count);

        // Rapor ekranında ve CSV'de görünür
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        Assert.Contains(no, await admin.GetHtmlAsync("/Reports/Escalations"));
        var csv = await admin.Client.GetAsync("/Reports/EscalationsCsv");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Contains("csv", csv.Content.Headers.ContentType?.MediaType ?? "");
        Assert.Contains(no, await csv.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Suresi_dolmamis_talep_eskale_edilmez()
    {
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        var (id, _) = QaOrtak.YeniTalep(_f, $"Zamani var {QaOrtak.Ek()}", _f.UserIdOf(ServiceDeskFactory.User),
            slaBitis: DateTime.UtcNow.AddHours(5), atananId: agentId, ekipId: 1);

        await SlaTuruAsync();

        var t = Talep(id);
        Assert.False(t.IsSlaBreached);
        Assert.Equal(0, t.EscalationLevel);
        Assert.Empty(Kayitlar(id));
    }

    [Fact]
    public async Task Manuel_eskalasyon_gerekce_ister_ve_manuel_kayit_olusturur()
    {
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        var (id, _) = QaOrtak.YeniTalep(_f, $"Manuel eskalasyon {QaOrtak.Ek()}", _f.UserIdOf(ServiceDeskFactory.User),
            slaBitis: DateTime.UtcNow.AddHours(6), atananId: agentId, ekipId: 1);

        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        // Gerekçesiz: reddedilir
        var r = await agent.PostFormAsync($"/Tickets/Escalate/{id}", $"/Tickets/Details/{id}", ("reason", "kısa"));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());
        Assert.Empty(Kayitlar(id));

        // Gerekçeli: seviye 1'e yükselir
        r = await agent.PostFormAsync($"/Tickets/Escalate/{id}", $"/Tickets/Details/{id}",
            ("reason", "Müşteri üretim hattında, beklenemez"));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        var kayit = Assert.Single(Kayitlar(id));
        Assert.True(kayit.IsManual);
        Assert.Equal(agentId, kayit.TriggeredById);
        Assert.Equal(1, Talep(id).EscalationLevel);

        // Talep detayında ve denetim kaydında görünür
        Assert.Contains("seviye 1", (await agent.GetHtmlAsync($"/Tickets/Details/{id}")).ToLower(new System.Globalization.CultureInfo("tr-TR")));
        Assert.True(_f.Query(db => db.AuditLogs.Any(a => a.Action == AuditAction.ManualEscalation && a.TicketId == id)));
    }

    [Fact]
    public async Task Cozulmus_talep_manuel_eskale_edilemez()
    {
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        var (id, _) = QaOrtak.YeniTalep(_f, $"Cozulmus {QaOrtak.Ek()}", _f.UserIdOf(ServiceDeskFactory.User),
            slaBitis: DateTime.UtcNow.AddHours(6), atananId: agentId, ekipId: 1);
        QaOrtak.Isle(_f, db =>
        {
            var t = db.Tickets.Single(x => x.Id == id);
            t.Status = TicketStatus.Resolved;
            t.ResolvedAt = DateTime.UtcNow;
        });

        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        await agent.PostFormAsync($"/Tickets/Escalate/{id}", $"/Tickets/Details/{id}",
            ("reason", "Çözülmüş talebi yükseltme denemesi"));

        Assert.Empty(Kayitlar(id));
    }

    [Fact]
    public async Task Eskalasyon_kurallari_ekrani_yalnizca_yoneticiye_acilir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var html = await admin.GetHtmlAsync("/EscalationRules");
        Assert.Contains("Seviye", html);

        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        Assert.NotEqual(HttpStatusCode.OK, (await agent.Client.GetAsync("/EscalationRules")).StatusCode);
    }
}
