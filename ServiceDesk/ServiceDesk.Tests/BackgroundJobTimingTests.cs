using ServiceDesk.Models;
using ServiceDesk.Services;
using ServiceDesk.Services.Approvals;
using ServiceDesk.Services.Notifications;

namespace ServiceDesk.Tests;

// ARKA PLAN SERVİSLERİNİN ZAMANA BAĞLI KARARLARI.
//
// Servisler (SLA monitör, kuyruk worker'ı, hatırlatma job'ları) saati
// AppTime.UtcNow'dan okur; karar verdikleri kurallar ise "şimdi"yi parametre
// alan saf metotlardadır. Böylece saat sabitlenip sınır anları (tam eşik,
// bir saniye önce / sonra) beklemeden denenebiliyor.

public class SlaMonitorTimingTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc);

    private static Ticket Talep(DateTime slaDue, DateTime? firstResponseDue = null) =>
        new() { SlaDueAt = slaDue, FirstResponseDueAt = firstResponseDue };

    // ───── Çözüm süresi ihlali ───────────────────────────────────────────

    [Fact]
    public void Sure_dolmadan_ihlal_sayilmaz() =>
        Assert.False(SlaMonitorService.IsBreachDue(Talep(Now.AddMinutes(1)), Now));

    [Fact]
    public void Tam_sinir_aninda_ihlal_sayilmaz() =>
        Assert.False(SlaMonitorService.IsBreachDue(Talep(Now), Now));

    [Fact]
    public void Sure_bir_saniye_gecince_ihlal_sayilir() =>
        Assert.True(SlaMonitorService.IsBreachDue(Talep(Now.AddSeconds(-1)), Now));

    [Fact]
    public void Isaretlenmis_ihlal_tekrar_islenmez()
    {
        var t = Talep(Now.AddHours(-3));
        t.IsSlaBreached = true;

        Assert.False(SlaMonitorService.IsBreachDue(t, Now));
    }

    // ───── "SLA yaklaşıyor" uyarısı ──────────────────────────────────────

    [Theory]
    [InlineData(121, false)]   // eşiğin dışında
    [InlineData(120, true)]    // tam eşik
    [InlineData(1, true)]
    [InlineData(0, false)]     // süre doldu: artık uyarı değil ihlal
    [InlineData(-5, false)]
    public void Uyari_esigi(int kalanDakika, bool beklenen) =>
        Assert.Equal(beklenen, SlaMonitorService.IsWarningDue(Talep(Now.AddMinutes(kalanDakika)), Now, 120));

    [Fact]
    public void Uyari_talep_basina_bir_kez_gider()
    {
        var t = Talep(Now.AddMinutes(30));
        t.SlaWarningSentAt = Now.AddMinutes(-5);

        Assert.False(SlaMonitorService.IsWarningDue(t, Now, 120));
    }

    [Fact]
    public void Politikanin_uyari_esigi_kullanilir()
    {
        var t = Talep(Now.AddMinutes(45));

        Assert.False(SlaMonitorService.IsWarningDue(t, Now, 30));
        Assert.True(SlaMonitorService.IsWarningDue(t, Now, 60));
    }

    // ───── İlk yanıt ihlali ──────────────────────────────────────────────

    [Fact]
    public void Ilk_yanit_suresi_gecince_isaretlenir() =>
        Assert.True(SlaMonitorService.IsFirstResponseBreachDue(Talep(Now.AddHours(5), Now.AddMinutes(-1)), Now));

    [Fact]
    public void Ilk_yanit_suresi_dolmadan_isaretlenmez() =>
        Assert.False(SlaMonitorService.IsFirstResponseBreachDue(Talep(Now.AddHours(5), Now.AddMinutes(1)), Now));

    [Fact]
    public void Yanit_verilmis_talepte_ilk_yanit_ihlali_olmaz()
    {
        var t = Talep(Now.AddHours(5), Now.AddMinutes(-1));
        t.FirstRespondedAt = Now.AddMinutes(-30);

        Assert.False(SlaMonitorService.IsFirstResponseBreachDue(t, Now));
    }

    [Fact]
    public void Ilk_yanit_hedefi_olmayan_talep_atlanir() =>
        Assert.False(SlaMonitorService.IsFirstResponseBreachDue(Talep(Now.AddHours(5)), Now));
}

public class QueueAndReminderTimingTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc);

    // ───── Bildirim kuyruğu worker'ı: üstel geri çekilme ─────────────────

    [Theory]
    [InlineData(1, 60)]
    [InlineData(2, 120)]
    [InlineData(3, 240)]
    [InlineData(4, 480)]
    public void Yeniden_deneme_suresi_her_denemede_ikiye_katlanir(int deneme, int saniye) =>
        Assert.Equal(Now.AddSeconds(saniye), DeliveryRetryPolicy.AfterFailure(deneme, Now, 10, 60, 3600).NextAttemptAt);

    [Fact]
    public void Yeniden_deneme_ust_siniri_asmaz() =>
        Assert.Equal(Now.AddSeconds(3600), DeliveryRetryPolicy.AfterFailure(9, Now, 10, 60, 3600).NextAttemptAt);

    [Fact]
    public void Deneme_hakki_bitince_vazgecilir()
    {
        var sonuc = DeliveryRetryPolicy.AfterFailure(10, Now, 10, 60, 3600);

        Assert.True(sonuc.GiveUp);
        Assert.Null(sonuc.NextAttemptAt);
    }

    // ───── Onay hatırlatma job'ı ─────────────────────────────────────────

    [Fact]
    public void Onay_hatirlatmasi_tam_esikte_gider() =>
        Assert.True(ApprovalReminderService.IsDue(Now.AddHours(-24), null, Now, 24, 24));

    [Fact]
    public void Onay_hatirlatmasi_esikten_bir_dakika_once_gitmez() =>
        Assert.False(ApprovalReminderService.IsDue(Now.AddHours(-24).AddMinutes(1), null, Now, 24, 24));

    [Fact]
    public void Onay_hatirlatmasi_aralik_dolmadan_tekrarlanmaz() =>
        Assert.False(ApprovalReminderService.IsDue(Now.AddDays(-5), Now.AddHours(-23), Now, 24, 24));

    [Fact]
    public void Onay_hatirlatmasi_aralik_dolunca_tekrarlanir() =>
        Assert.True(ApprovalReminderService.IsDue(Now.AddDays(-5), Now.AddHours(-24), Now, 24, 24));

    // ───── Uygunsuzluk termin hatırlatması ───────────────────────────────

    [Fact]
    public void Termine_pencere_kadar_kala_yaklasiyor_hatirlatmasi_gider() =>
        Assert.Equal(NonconformityReminderKind.DueSoon,
            NonconformityReminderService.KindFor(NonconformityStatus.InProgress, Now.AddHours(48), null, Now, 48));

    [Fact]
    public void Pencereden_once_hatirlatma_gitmez() =>
        Assert.Equal(NonconformityReminderKind.None,
            NonconformityReminderService.KindFor(NonconformityStatus.InProgress, Now.AddHours(48).AddMinutes(1), null, Now, 48));

    [Fact]
    public void Termin_gecince_yaklasiyor_hatirlatmasindan_sonra_gecikme_bildirilir() =>
        Assert.Equal(NonconformityReminderKind.Overdue,
            NonconformityReminderService.KindFor(NonconformityStatus.InProgress, Now.AddMinutes(-1), Now.AddHours(-30), Now, 48));

    [Fact]
    public void Gecikme_bildirimi_bir_kez_gider() =>
        Assert.Equal(NonconformityReminderKind.None,
            NonconformityReminderService.KindFor(NonconformityStatus.InProgress, Now.AddHours(-5), Now.AddHours(-1), Now, 48));

    // ───── Günlük özet e-postası ─────────────────────────────────────────

    [Fact]
    public void Gunluk_ozet_saatinden_once_gonderilmez()
    {
        var yerel = new DateTime(2026, 11, 27, 7, 59, 0);

        Assert.Null(DailyDigestService.TodaysSlotUtc(AppTime.ToUtc(yerel), 8));
    }

    [Fact]
    public void Gunluk_ozet_saati_gelince_gonderilir()
    {
        var yerel = new DateTime(2026, 11, 27, 8, 0, 0);

        Assert.Equal(AppTime.ToUtc(yerel), DailyDigestService.TodaysSlotUtc(AppTime.ToUtc(yerel), 8));
    }
}
