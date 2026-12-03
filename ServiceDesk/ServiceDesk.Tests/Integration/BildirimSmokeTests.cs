using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;
using ServiceDesk.Services.Notifications;

namespace ServiceDesk.Tests.Integration;

// BİLDİRİM SMOKE TESTLERİ (haftalık görev listesi)
//
//   ✓ Bildirim tercihleri (Profil): uygulama içi / e-posta / günlük özet
//     kaydedilir ve NotificationService + NotificationDispatcher bunlara uyar
//   ✓ Kritik bildirimler (SLA ihlali, eskalasyon, onay bekleyen) kullanıcı
//     tercihiyle KAPATILAMAZ — form kurcalansa bile uygulama içi kayıt düşer
//   ✓ Günlük özet (DailyDigestService): açık kullanıcıya bir kez, kapalıya hiç
//   ✓ Okunmamış sayaç önbelleği (UnreadCountCache) yeni bildirimde / okununca
//     hemen güncellenir
//   ✓ Kuyruk: başarısız gönderim üstel aralıkla yeniden denenir, sınırda
//     "başarısız" olur, yönetici ekranından yeniden kuyruğa alınır
public class BildirimSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public BildirimSmokeTests(ServiceDeskFactory factory) => _f = factory;

    // Uygulamanın kendi kodu (controller / SLA job) gibi bildirim kuyruğa alır
    private void Kuyrukla(int aliciId, NotificationType tur, string baslik)
    {
        using var scope = _f.Services.CreateScope();
        var notify = scope.ServiceProvider.GetRequiredService<NotificationService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        notify.Queue(aliciId, tur, baslik, "QA smoke bildirimi");
        db.SaveChanges();
    }

    private List<Notification> Bildirimler(int aliciId, string baslik) =>
        _f.Query(db => db.Notifications.AsNoTracking()
            .Where(n => n.RecipientId == aliciId && n.Title == baslik).ToList());

    private static (string, string)[] Tercih(int i, NotificationType tur, bool inApp, bool email, bool sms = false) => new[]
    {
        ($"prefs[{i}].Type", tur.ToString()),
        ($"prefs[{i}].InApp", inApp ? "true" : "false"),
        ($"prefs[{i}].Email", email ? "true" : "false"),
        ($"prefs[{i}].Sms", sms ? "true" : "false"),
    };

    // ───── Tercihler uçtan uca ───────────────────────────────────────────

    [Fact]
    public async Task Kapatilan_kanal_icin_bildirim_uretilmez_acilan_kanal_gonderilir()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        var id = _f.UserIdOf(hesap);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        // Yeni yorum: uygulama içi KAPALI, e-posta AÇIK
        var alanlar = Tercih(0, NotificationType.NewComment, inApp: false, email: true)
            .Append(("dailyDigest", "true")).ToArray();
        var r = await b.PostFormAsync("/Profile/Preferences", "/Profile", alanlar);
        Assert.Equal("/Profile", r.Location());

        var kayit = _f.Query(db => db.NotificationPreferences.AsNoTracking()
            .Single(p => p.UserId == id && p.Type == NotificationType.NewComment));
        Assert.False(kayit.InApp);
        Assert.True(kayit.Email);

        var baslik = $"Yorum bildirimi {QaOrtak.Ek()}";
        Kuyrukla(id, NotificationType.NewComment, baslik);

        var uretilen = Bildirimler(id, baslik);
        Assert.DoesNotContain(uretilen, n => n.Channel == NotificationChannel.InApp);
        var eposta = Assert.Single(uretilen, n => n.Channel == NotificationChannel.Email);
        Assert.False(eposta.IsSent);

        // Kuyruk worker'ının yaptığı iş: e-posta gerçekten gönderilir
        using (var scope = _f.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverDueAsync();

        Assert.True(_f.Query(db => db.Notifications.AsNoTracking().Single(n => n.Id == eposta.Id).IsSent));
        Assert.Contains(_f.Email.All, m => m.To == hesap.Email && (m.Subject + m.HtmlBody).Contains(baslik));
    }

    [Fact]
    public async Task Eposta_kapatilinca_eposta_kuyruga_girmez()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        var id = _f.UserIdOf(hesap);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        await b.PostFormAsync("/Profile/Preferences", "/Profile",
            Tercih(0, NotificationType.ApprovalDecided, inApp: true, email: false));

        var baslik = $"Onay sonucu {QaOrtak.Ek()}";
        Kuyrukla(id, NotificationType.ApprovalDecided, baslik);

        var uretilen = Bildirimler(id, baslik);
        Assert.Single(uretilen, n => n.Channel == NotificationChannel.InApp);
        Assert.DoesNotContain(uretilen, n => n.Channel == NotificationChannel.Email);
    }

    // ───── Kritik bildirimler kapatılamaz ────────────────────────────────

    [Theory]
    [InlineData(NotificationType.SlaBreach)]
    [InlineData(NotificationType.Escalation)]
    [InlineData(NotificationType.ApprovalPending)]
    public async Task Kritik_bildirim_tercihle_kapatilamaz_form_kurcalansa_bile(NotificationType tur)
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.Agent);
        var id = _f.UserIdOf(hesap);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        // Ekrandaki kutu kilitli; istek elle hazırlanıp "kapalı" gönderilir
        await b.PostFormAsync("/Profile/Preferences", "/Profile",
            Tercih(0, tur, inApp: false, email: false, sms: false));

        // Kayıtta bile kapalı yazılmaz
        Assert.True(_f.Query(db => db.NotificationPreferences.AsNoTracking()
            .Single(p => p.UserId == id && p.Type == tur).InApp));

        var baslik = $"Kritik {tur} {QaOrtak.Ek()}";
        Kuyrukla(id, tur, baslik);

        Assert.Single(Bildirimler(id, baslik), n => n.Channel == NotificationChannel.InApp);
    }

    [Fact]
    public async Task Profil_ekraninda_kritik_turlerin_kutusu_kilitli_gorunur()
    {
        using var b = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var html = await b.GetHtmlAsync("/Profile");
        var kilitli = Regex.Matches(html, "uygulama içi bildirim kapatılamaz").Count;

        // En az: SLA ihlali, eskalasyon, onay bekleyen (+ atama, uygunsuzluk …)
        Assert.True(kilitli >= 3, $"Kilitli kutu sayısı {kilitli}");
    }

    // ───── Günlük özet ───────────────────────────────────────────────────

    private DailyDigestService OzetServisi() => new(
        _f.Services.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new NotificationSettings { DigestEnabled = true, DigestHourLocal = 0 }),
        NullLogger<DailyDigestService>.Instance);

    [Fact]
    public async Task Gunluk_ozet_acik_kullaniciya_gunde_bir_kez_kapali_kullaniciya_hic_gitmez()
    {
        var acik = QaOrtak.YeniHesap(_f, UserRole.User);
        var kapali = QaOrtak.YeniHesap(_f, UserRole.User);
        var acikId = _f.UserIdOf(acik);
        var kapaliId = _f.UserIdOf(kapali);

        // İkisinin de açık talebi var (özetin anlatacak bir şeyi olsun)
        var t1 = QaOrtak.YeniTalep(_f, $"Ozet talebi {QaOrtak.Ek()}", acikId, DateTime.UtcNow.AddDays(1));
        QaOrtak.YeniTalep(_f, $"Ozet talebi {QaOrtak.Ek()}", kapaliId, DateTime.UtcNow.AddDays(1));

        // Kapalı kullanıcı tercihini profilden kapatır
        using (var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, kapali, ServiceDeskFactory.Password))
        {
            await b.PostFormAsync("/Profile/Preferences", "/Profile", ("dailyDigest", "false"));
        }
        Assert.False(_f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == kapaliId).DailyDigestEnabled));

        await OzetServisi().RunOnceAsync();

        var ozet = _f.Query(db => db.Notifications.AsNoTracking()
            .Where(n => n.RecipientId == acikId && n.Type == NotificationType.DailyDigest).ToList());
        var tek = Assert.Single(ozet);
        Assert.Equal(NotificationChannel.Email, tek.Channel);
        Assert.Contains(t1.Number, tek.Message);

        Assert.Empty(_f.Query(db => db.Notifications.AsNoTracking()
            .Where(n => n.RecipientId == kapaliId && n.Type == NotificationType.DailyDigest).ToList()));

        // Aynı gün ikinci tur: tekrar gönderilmez
        await OzetServisi().RunOnceAsync();
        Assert.Equal(1, _f.Query(db => db.Notifications.Count(n => n.RecipientId == acikId && n.Type == NotificationType.DailyDigest)));
    }

    // ───── Okunmamış sayaç önbelleği ─────────────────────────────────────

    private static async Task<int> SayacAsync(TestBrowser b)
    {
        var (status, body) = await b.GetJsonAsync("/Notifications/UnreadCount");
        Assert.Equal(HttpStatusCode.OK, status);
        return body.GetProperty("count").GetInt32();
    }

    [Fact]
    public async Task Okunmamis_sayaci_yeni_bildirimde_ve_okununca_hemen_guncellenir()
    {
        var hesap = QaOrtak.YeniHesap(_f, UserRole.User);
        var id = _f.UserIdOf(hesap);
        using var b = await TestBrowser.LoginAsync(_f.CreateBrowserClient(), _f.Sms, hesap, ServiceDeskFactory.Password);

        var once = await SayacAsync(b);   // önbelleğe girer

        Kuyrukla(id, NotificationType.ApprovalDecided, $"Sayac 1 {QaOrtak.Ek()}");
        Kuyrukla(id, NotificationType.ApprovalDecided, $"Sayac 2 {QaOrtak.Ek()}");

        // 60 sn'lik önbellek süresi beklenmeden yeni değer görünür
        Assert.Equal(once + 2, await SayacAsync(b));

        await b.PostFormAsync("/Notifications/MarkRead");
        Assert.Equal(0, await SayacAsync(b));
    }
}

// ───── Kuyruk: yeniden deneme ve yönetici ekranı ──────────────────────────

// İlk N gönderimi başarısız olan e-posta sunucusu
public sealed class BozukEpostaSunucusu : IEmailSender
{
    public int KalanHata;
    public int Basarili;

    public Task SendAsync(string to, string subject, string htmlBody, string? plainText = null)
    {
        if (Interlocked.Decrement(ref KalanHata) >= 0)
            throw new InvalidOperationException("SMTP 451: geçici hata (test)");
        Interlocked.Increment(ref Basarili);
        return Task.CompletedTask;
    }
}

public class BozukEpostaFactory : ServiceDeskFactory
{
    public BozukEpostaSunucusu Sunucu { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(Sunucu);
        });
    }
}

public class MesajKuyruguSmokeTests : IClassFixture<BozukEpostaFactory>
{
    private readonly BozukEpostaFactory _f;

    public MesajKuyruguSmokeTests(BozukEpostaFactory factory) => _f = factory;

    private async Task<int> TeslimEtAsync()
    {
        using var scope = _f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverDueAsync();
    }

    [Fact]
    public async Task Basarisiz_gonderim_yeniden_denenir_sinirda_basarisiz_olur_yonetici_yeniden_kuyruga_alir()
    {
        var cfg = _f.Services.GetRequiredService<IOptions<ServiceDesk.Services.Messaging.MessagingSettings>>().Value.Queue;
        var aliciId = _f.UserIdOf(ServiceDeskFactory.Agent);
        var baslik = $"Kuyruk testi {QaOrtak.Ek()}";

        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            scope.ServiceProvider.GetRequiredService<NotificationService>()
                .QueueEmail(aliciId, NotificationType.Assigned, baslik, "Kuyruk denemesi");
            db.SaveChanges();
        }
        var nid = _f.Query(db => db.Notifications.AsNoTracking().Single(n => n.Title == baslik).Id);
        Notification Kayit() => _f.Query(db => db.Notifications.AsNoTracking().Single(n => n.Id == nid));

        _f.Sunucu.KalanHata = cfg.MaxAttempts;   // hepsi başarısız olsun

        // 1. deneme: hata → bir sonraki deneme ~RetryBaseSeconds sonra
        var basla = DateTime.UtcNow;
        await TeslimEtAsync();
        var k = Kayit();
        Assert.Equal(1, k.AttemptCount);
        Assert.False(k.IsSent);
        Assert.False(k.IsFailed);
        Assert.Contains("SMTP 451", k.SendError);
        Assert.NotNull(k.NextAttemptAt);
        Assert.InRange((k.NextAttemptAt!.Value - basla).TotalSeconds, cfg.RetryBaseSeconds - 5, cfg.RetryBaseSeconds + 30);

        // Zamanı gelmeden tekrar denenmez
        await TeslimEtAsync();
        Assert.Equal(1, Kayit().AttemptCount);

        // Kalan denemeler: zamanı "geldi" yapıp sınır dolana kadar
        for (var i = 2; i <= cfg.MaxAttempts; i++)
        {
            QaOrtak.Isle(_f, db => db.Notifications.Single(n => n.Id == nid).NextAttemptAt = DateTime.UtcNow.AddSeconds(-1));
            await TeslimEtAsync();
        }
        k = Kayit();
        Assert.Equal(cfg.MaxAttempts, k.AttemptCount);
        Assert.True(k.IsFailed);
        Assert.Null(k.NextAttemptAt);

        // Yönetici kuyruk ekranında "başarısız" listesinde görünür
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        Assert.Contains(baslik, await admin.GetHtmlAsync("/MessageQueue?state=failed"));

        // Yeniden kuyruğa al → sunucu düzeldi → gönderilir
        var r = await admin.PostFormAsync("/MessageQueue/Retry", "/MessageQueue", ("id", k.Id.ToString()));
        Assert.Equal("/MessageQueue", r.Location());
        k = Kayit();
        Assert.False(k.IsFailed);
        Assert.Equal(0, k.AttemptCount);

        _f.Sunucu.KalanHata = 0;
        await TeslimEtAsync();
        Assert.True(Kayit().IsSent);
        Assert.True(_f.Sunucu.Basarili >= 1);
        Assert.Contains(baslik, await admin.GetHtmlAsync("/MessageQueue?state=sent"));
    }

    [Fact]
    public async Task Destek_personeli_kuyruk_ekranini_acamaz()
    {
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var r = await agent.Client.GetAsync("/MessageQueue");
        Assert.NotEqual(HttpStatusCode.OK, r.StatusCode);
    }
}
