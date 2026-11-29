using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// ───── OTOMATİK UYGUNSUZLUK ÜRETİMİ (SDS-267) ────────────────────────────────
//
// İki tetikleyici var ve ikisi de appsettings.json → "Quality" eşiklerine bağlı:
//
//   • SLA ihlali        → SlaMonitorService.ScanAsync (dakikada bir tarama)
//                         → NonconformityService.QueueForSlaBreachAsync
//   • Düşük memnuniyet  → PortalController.Feedback (anket kaydetme)
//                         → NonconformityService.QueueForLowSatisfactionAsync
//
// Burada üç şey doğrulanıyor:
//   1. Kayıt bir kez üretilir, aynı kaynaktan ikinci kez üretilmez (ExistsAsync)
//   2. Düşük memnuniyet akışı gerçek HTTP anket gönderimiyle çalışır
//   3. Eşik değeri değişince davranış değişir
public class AutoNonconformityTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;

    public AutoNonconformityTests(ServiceDeskFactory factory) => _factory = factory;

    // Verilen eşiklerle bir NonconformityService kurar ve işi yapar.
    // Eşikler appsettings'ten değil parametreden geldiği için aynı veri
    // üzerinde farklı eşiklerin etkisi ölçülebiliyor.
    private async Task<T> ServisleAsync<T>(
        QualitySettings ayarlar, Func<NonconformityService, AppDbContext, Task<T>> is_)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notify = scope.ServiceProvider.GetRequiredService<NotificationService>();
        var servis = new NonconformityService(db, notify, Options.Create(ayarlar));

        var sonuc = await is_(servis, db);
        await db.SaveChangesAsync();     // servis SaveChanges çağırmaz, çağıran kaydeder
        return sonuc;
    }

    private static QualitySettings Ayarlar(double esik = 2.5, int kritikPuan = 1) => new()
    {
        LowSatisfactionThreshold = esik,
        CriticalQuestionScore = kritikPuan,
        CorrectiveActionDueDays = 7
    };

    // Çözülmüş, test kullanıcısına ait talep üretir
    private int TalepAc(string baslik, bool slaIhlali = false)
    {
        return _factory.Query(db =>
        {
            var user = db.Users.First(u => u.Email == ServiceDeskFactory.User.Email);
            var simdi = DateTime.UtcNow;
            var t = new Ticket
            {
                Title = baslik,
                Description = "Otomatik uygunsuzluk testi",
                Type = TicketType.Incident,
                Priority = Priority.Medium,
                CategoryId = 2,
                RequesterId = user.Id,
                RequesterName = user.FullName,
                Status = TicketStatus.Resolved,
                ApprovalStatus = ApprovalStatus.NotRequired,
                CreatedAt = simdi.AddHours(-5),
                ResolvedAt = simdi.AddHours(-1),
                SlaDueAt = slaIhlali ? simdi.AddHours(-3) : simdi.AddHours(10),
                IsSlaBreached = slaIhlali
            };
            db.Tickets.Add(t);
            db.SaveChanges();
            t.Number = Ui.BuildTicketNumber(t);
            db.SaveChanges();
            return t.Id;
        });
    }

    private int KayitSayisi(int ticketId, NonconformitySource kaynak) =>
        _factory.Query(db => db.Nonconformities
            .IgnoreQueryFilters()
            .Count(n => n.TicketId == ticketId && n.Source == kaynak));

    // ───── 1. SLA ihlali ────────────────────────────────────────────────

    [Fact]
    public async Task Sla_ihlalinde_uygunsuzluk_bir_kez_uretilir()
    {
        var ticketId = TalepAc("SLA ihlali uygunsuzluk testi", slaIhlali: true);

        // SlaMonitorService her dakika aynı talebi görür: ikinci tarama
        // ikinci kayıt açmamalı
        var ilk = await ServisleAsync(Ayarlar(), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == ticketId);
            return await servis.QueueForSlaBreachAsync(t);
        });

        Assert.True(ilk, "SLA ihlali için uygunsuzluk açılmadı");
        Assert.Equal(1, KayitSayisi(ticketId, NonconformitySource.SlaBreach));

        var ikinci = await ServisleAsync(Ayarlar(), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == ticketId);
            return await servis.QueueForSlaBreachAsync(t);
        });

        Assert.False(ikinci, "Aynı talep için ikinci SLA uygunsuzluğu açıldı");
        Assert.Equal(1, KayitSayisi(ticketId, NonconformitySource.SlaBreach));

        // Kayıt açık, sorumlusu atanmış ve termini CorrectiveActionDueDays sonra
        var kayit = _factory.Query(db => db.Nonconformities
            .IgnoreQueryFilters()
            .First(n => n.TicketId == ticketId && n.Source == NonconformitySource.SlaBreach));

        Assert.Equal(NonconformityStatus.Open, kayit.Status);
        Assert.NotNull(kayit.DueAt);
        Assert.NotNull(kayit.ResponsibleId);
        Assert.Contains("hizmet seviyesi", kayit.Description);
    }

    // ───── 2. Düşük memnuniyet: eşik davranışı ──────────────────────────

    [Fact]
    public async Task Esik_altinda_puan_uygunsuzluk_acar_esik_ustunde_acmaz()
    {
        // Ortalama 2,0 — varsayılan eşik (2,5) altında
        var dusukId = TalepAc("Düşük memnuniyet testi");
        var acildi = await ServisleAsync(Ayarlar(esik: 2.5), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == dusukId);
            return await servis.QueueForLowSatisfactionAsync(t, 2.0, Cevaplar(2, 2), null);
        });

        Assert.True(acildi);
        Assert.Equal(1, KayitSayisi(dusukId, NonconformitySource.LowSatisfaction));

        // Ortalama 4,0 — eşiğin üstünde, kritik puan da yok
        var yuksekId = TalepAc("Yüksek memnuniyet testi");
        var acilmadi = await ServisleAsync(Ayarlar(esik: 2.5), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == yuksekId);
            return await servis.QueueForLowSatisfactionAsync(t, 4.0, Cevaplar(4, 4), null);
        });

        Assert.False(acilmadi);
        Assert.Equal(0, KayitSayisi(yuksekId, NonconformitySource.LowSatisfaction));
    }

    [Fact]
    public async Task Esik_yukseltilince_ayni_puan_uygunsuzluk_acar()
    {
        // AYNI puanlar (ortalama 3,0) iki farklı eşikle değerlendirilir.
        // Eşik 2,5 → tetiklenmez · eşik 3,5 → tetiklenir.
        // Böylece davranışın appsettings'teki Quality eşiğine bağlı olduğu
        // kanıtlanır.
        var altId = TalepAc("Eşik 2,5 testi");
        var tetiklenmedi = await ServisleAsync(Ayarlar(esik: 2.5), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == altId);
            return await servis.QueueForLowSatisfactionAsync(t, 3.0, Cevaplar(3, 3), null);
        });
        Assert.False(tetiklenmedi);
        Assert.Equal(0, KayitSayisi(altId, NonconformitySource.LowSatisfaction));

        var ustId = TalepAc("Eşik 3,5 testi");
        var tetiklendi = await ServisleAsync(Ayarlar(esik: 3.5), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == ustId);
            return await servis.QueueForLowSatisfactionAsync(t, 3.0, Cevaplar(3, 3), null);
        });
        Assert.True(tetiklendi, "Eşik yükseltildiği hâlde uygunsuzluk açılmadı");
        Assert.Equal(1, KayitSayisi(ustId, NonconformitySource.LowSatisfaction));
    }

    [Fact]
    public async Task Kritik_soru_puani_ortalama_yeterken_de_uygunsuzluk_acar()
    {
        // 5 ve 1: ortalama 3,0 eşiğin (2,5) üstünde ama bir soru kritik
        // düşük puan almış → CriticalQuestionScore = 1 kuralı tetikler
        var id = TalepAc("Kritik soru puanı testi");

        var acildi = await ServisleAsync(Ayarlar(esik: 2.5, kritikPuan: 1), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == id);
            return await servis.QueueForLowSatisfactionAsync(t, 3.0, Cevaplar(5, 1), null);
        });

        Assert.True(acildi);
        Assert.Equal(1, KayitSayisi(id, NonconformitySource.LowSatisfaction));

        // Kritik puan kuralı kapatılırsa (0) aynı veri tetiklemez
        var kapaliId = TalepAc("Kritik soru kuralı kapalı testi");
        var acilmadi = await ServisleAsync(Ayarlar(esik: 2.5, kritikPuan: 0), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == kapaliId);
            return await servis.QueueForLowSatisfactionAsync(t, 3.0, Cevaplar(5, 1), null);
        });

        Assert.False(acilmadi);
        Assert.Equal(0, KayitSayisi(kapaliId, NonconformitySource.LowSatisfaction));
    }

    [Fact]
    public async Task Ayni_talep_icin_ikinci_dusuk_memnuniyet_kaydi_acilmaz()
    {
        var id = TalepAc("Tekrar koruması testi");

        var ilk = await ServisleAsync(Ayarlar(), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == id);
            return await servis.QueueForLowSatisfactionAsync(t, 1.5, Cevaplar(1, 2), null);
        });
        Assert.True(ilk);

        var ikinci = await ServisleAsync(Ayarlar(), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == id);
            return await servis.QueueForLowSatisfactionAsync(t, 1.5, Cevaplar(1, 2), null);
        });

        Assert.False(ikinci);
        Assert.Equal(1, KayitSayisi(id, NonconformitySource.LowSatisfaction));
    }

    // İki KAYNAK birbirinden bağımsız: aynı talep hem SLA hem memnuniyet
    // kaydı alabilir (ExistsAsync kaynak bazlı çalışıyor)
    [Fact]
    public async Task Iki_kaynak_ayni_talepte_ayri_kayit_acar()
    {
        var id = TalepAc("İki kaynak testi", slaIhlali: true);

        await ServisleAsync(Ayarlar(), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == id);
            return await servis.QueueForSlaBreachAsync(t);
        });
        await ServisleAsync(Ayarlar(), async (servis, db) =>
        {
            var t = await db.Tickets.FirstAsync(x => x.Id == id);
            return await servis.QueueForLowSatisfactionAsync(t, 1.0, Cevaplar(1, 1), null);
        });

        Assert.Equal(1, KayitSayisi(id, NonconformitySource.SlaBreach));
        Assert.Equal(1, KayitSayisi(id, NonconformitySource.LowSatisfaction));
    }

    // ───── 3. Gerçek anket gönderimi (uçtan uca) ────────────────────────

    [Fact]
    public async Task Portaldan_dusuk_puanli_anket_uygunsuzluk_uretir()
    {
        var ticketId = TalepAc("Portal anket uygunsuzluk testi");

        // Aktif şablonun aktif soruları
        var sorular = _factory.Query(db => db.SurveyTemplates
            .Include(t => t.Questions)
            .Where(t => t.IsActive)
            .SelectMany(t => t.Questions.Where(q => q.IsActive))
            .Select(q => q.Id)
            .ToList());
        Assert.NotEmpty(sorular);

        using var user = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.User);

        // Bütün sorulara en düşük puan: ortalama 1,0 → eşiğin (2,5) altında
        var alanlar = new List<(string, string)>
        {
            ("id", ticketId.ToString()),
            ("comment", "Çözüm çok uzun sürdü, bilgilendirilmedim.")
        };
        alanlar.AddRange(sorular.Select(q => ($"q{q}", "1")));

        var r = await user.PostFormAsync("/Portal/Feedback", "/Portal", alanlar.ToArray());
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        // Anket kaydedildi
        Assert.Equal(1, _factory.Query(db => db.SurveyResponses
            .IgnoreQueryFilters().Count(x => x.TicketId == ticketId)));

        // Ve düşük memnuniyet uygunsuzluğu otomatik açıldı
        Assert.Equal(1, KayitSayisi(ticketId, NonconformitySource.LowSatisfaction));

        var kayit = _factory.Query(db => db.Nonconformities
            .IgnoreQueryFilters()
            .First(n => n.TicketId == ticketId && n.Source == NonconformitySource.LowSatisfaction));
        Assert.Equal(NonconformityStatus.Open, kayit.Status);
        Assert.NotNull(kayit.DueAt);

        // ── Aynı talep ikinci kez değerlendirilemez → ikinci kayıt da açılmaz ──
        r = await user.PostFormAsync("/Portal/Feedback", "/Portal", alanlar.ToArray());
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        Assert.Equal(1, _factory.Query(db => db.SurveyResponses
            .IgnoreQueryFilters().Count(x => x.TicketId == ticketId)));
        Assert.Equal(1, KayitSayisi(ticketId, NonconformitySource.LowSatisfaction));
    }

    [Fact]
    public async Task Portaldan_yuksek_puanli_anket_uygunsuzluk_uretmez()
    {
        var ticketId = TalepAc("Portal yüksek puan testi");

        var sorular = _factory.Query(db => db.SurveyTemplates
            .Include(t => t.Questions)
            .Where(t => t.IsActive)
            .SelectMany(t => t.Questions.Where(q => q.IsActive))
            .Select(q => q.Id)
            .ToList());

        using var user = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.User);

        var alanlar = new List<(string, string)> { ("id", ticketId.ToString()) };
        alanlar.AddRange(sorular.Select(q => ($"q{q}", "5")));

        var r = await user.PostFormAsync("/Portal/Feedback", "/Portal", alanlar.ToArray());
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        Assert.Equal(1, _factory.Query(db => db.SurveyResponses
            .IgnoreQueryFilters().Count(x => x.TicketId == ticketId)));
        Assert.Equal(0, KayitSayisi(ticketId, NonconformitySource.LowSatisfaction));
    }

    private static List<NonconformityPolicy.AnswerScore> Cevaplar(params int[] puanlar) =>
        puanlar.Select((p, i) => new NonconformityPolicy.AnswerScore($"Soru {i + 1}", p)).ToList();
}
