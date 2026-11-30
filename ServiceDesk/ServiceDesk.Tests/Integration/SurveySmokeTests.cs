using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// SDS-316 — MEMNUNİYET ANKETİ YÖNETİMİ SMOKE
//
// SurveyTemplateRules / SurveyPolicy kurallarının EKRANDA uygulandığını,
// hatırlatma işinin gecikme ve "bir kez" kuralını, doldurma süresinin (TTL)
// Türkçe açıklamayla reddedildiğini ve pasifleştirilen sorunun eski
// cevaplarının raporda kaybolmadığını doğrular.
// UAT tablosu: E bölümü K-12…K-14.
//
// Seed'de "Destek Memnuniyet Anketi" (Id = 1) AKTİF ve üç sorulu. Tek aktif
// şablon kuralı yüzünden senaryolar birbirini etkileyebilir: aktifliği
// değiştiren her senaryo işini bitirince seed şablonunu geri aktif eder.
public class SurveySmokeTests : IClassFixture<ServiceDeskFactory>
{
    private const int SeedTemplateId = 1;

    private readonly ServiceDeskFactory _f;

    public SurveySmokeTests(ServiceDeskFactory factory) => _f = factory;

    private static string Ek() => Guid.NewGuid().ToString("N")[..6];

    private async Task<int> SablonAcAsync(TestBrowser admin, string ad)
    {
        var r = await admin.PostFormAsync("/Surveys/SaveTemplate", "/Profile", ("id", "0"), ("name", ad));
        Assert.StartsWith("/Surveys/Questions", r.Location());
        return _f.Query(db => db.SurveyTemplates.AsNoTracking().Single(t => t.Name == ad).Id);
    }

    private async Task<int> SoruEkleAsync(TestBrowser admin, int templateId, string metin)
    {
        var r = await admin.PostFormAsync("/Surveys/AddQuestion", "/Profile",
            ("templateId", templateId.ToString()), ("text", metin));
        Assert.StartsWith("/Surveys/Questions", r.Location());
        return _f.Query(db => db.SurveyQuestions.AsNoTracking()
            .Single(q => q.TemplateId == templateId && q.Text == metin).Id);
    }

    private SurveyTemplate Sablon(int id) =>
        _f.Query(db => db.SurveyTemplates.AsNoTracking().Single(t => t.Id == id));

    private List<SurveyQuestion> Sorular(int templateId) =>
        _f.Query(db => db.SurveyQuestions.AsNoTracking()
            .Where(q => q.TemplateId == templateId)
            .OrderBy(q => q.SortOrder).ThenBy(q => q.Id).ToList());

    private void Isle(Action<AppDbContext> islem)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        islem(db);
        db.SaveChanges();
    }

    // Seed şablonunu yeniden tek aktif şablon yapar
    private void SeedSablonunuGeriAlAsync() => Isle(db =>
    {
        foreach (var t in db.SurveyTemplates)
            t.IsActive = t.Id == SeedTemplateId;
        foreach (var q in db.SurveyQuestions.Where(q => q.TemplateId == SeedTemplateId))
            q.IsActive = true;
    });

    // ───── K-12: şablon ve soru yönetimi ────────────────────────────────

    [Fact]
    public async Task K12_sablon_olusturulur_soru_eklenir_sira_degisir_soru_pasiflesir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Kurulum Anketi {Ek()}";

        // Yeni şablon her zaman PASİF açılır: aktifleştirme tek kapıdan geçer
        var templateId = await SablonAcAsync(admin, ad);
        Assert.False(Sablon(templateId).IsActive);
        Assert.Contains("pasif olarak eklendi", await admin.GetHtmlAsync($"/Surveys/Questions/{templateId}"));

        var s1 = await SoruEkleAsync(admin, templateId, "Kurulum süresi yeterli miydi?");
        var s2 = await SoruEkleAsync(admin, templateId, "Kurulum sonrası bilgilendirme yeterli miydi?");
        var s3 = await SoruEkleAsync(admin, templateId, "Ekip ilgisinden memnun kaldınız mı?");

        // Sıra numarası 10'un katları
        Assert.Equal(new[] { 10, 20, 30 }, Sorular(templateId).Select(q => q.SortOrder));
        Assert.Equal(new[] { s1, s2, s3 }, Sorular(templateId).Select(q => q.Id));

        // Son soruyu bir yukarı taşı
        await admin.PostFormAsync("/Surveys/MoveQuestion", "/Profile",
            ("id", s3.ToString()), ("delta", "-1"));
        Assert.Equal(new[] { s1, s3, s2 }, Sorular(templateId).Select(q => q.Id));
        Assert.Equal(new[] { 10, 20, 30 }, Sorular(templateId).Select(q => q.SortOrder));

        // İlk soruyu bir aşağı taşı
        await admin.PostFormAsync("/Surveys/MoveQuestion", "/Profile",
            ("id", s1.ToString()), ("delta", "1"));
        Assert.Equal(new[] { s3, s1, s2 }, Sorular(templateId).Select(q => q.Id));

        // Uçtaki soru daha yukarı gitmez (sıra bozulmaz)
        await admin.PostFormAsync("/Surveys/MoveQuestion", "/Profile",
            ("id", s3.ToString()), ("delta", "-1"));
        Assert.Equal(new[] { s3, s1, s2 }, Sorular(templateId).Select(q => q.Id));

        // Geçersiz yön reddedilir
        await admin.PostFormAsync("/Surveys/MoveQuestion", "/Profile",
            ("id", s3.ToString()), ("delta", "5"));
        Assert.Contains("Geçersiz taşıma yönü.", await admin.GetHtmlAsync($"/Surveys/Questions/{templateId}"));
        Assert.Equal(new[] { s3, s1, s2 }, Sorular(templateId).Select(q => q.Id));

        // Pasifleştirme: PASİF şablonun sorusu serbestçe kapatılır (silinmez)
        await admin.PostFormAsync("/Surveys/ToggleQuestion", "/Profile", ("id", s2.ToString()));
        Assert.False(Sorular(templateId).Single(q => q.Id == s2).IsActive);
        Assert.Equal(3, Sorular(templateId).Count);   // kayıt yerinde

        var html = await admin.GetHtmlAsync($"/Surveys/Questions/{templateId}");
        Assert.Contains("Soru pasifleştirildi", html);
        Assert.Contains("geçmiş yanıtlar korunuyor", html);

        // Yeniden açılabilir
        await admin.PostFormAsync("/Surveys/ToggleQuestion", "/Profile", ("id", s2.ToString()));
        Assert.True(Sorular(templateId).Single(q => q.Id == s2).IsActive);
    }

    [Fact]
    public async Task K12b_sablon_ve_soru_kurallari_ekranda_uygulanir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Kural Anketi {Ek()}";
        var templateId = await SablonAcAsync(admin, ad);

        // Boş ad
        await admin.PostFormAsync("/Surveys/SaveTemplate", "/Profile", ("id", "0"), ("name", "   "));
        Assert.Contains("Anket adı boş olamaz.", await admin.GetHtmlAsync("/Surveys/Templates"));

        // Ad uzunluğu (SurveyTemplateRules.MaxNameLength = 100)
        await admin.PostFormAsync("/Surveys/SaveTemplate", "/Profile",
            ("id", "0"), ("name", new string('a', SurveyTemplateRules.MaxNameLength + 1)));
        Assert.Contains($"Anket adı en fazla {SurveyTemplateRules.MaxNameLength} karakter olabilir.",
            await admin.GetHtmlAsync("/Surveys/Templates"));

        // Yinelenen ad ("Anket" / " anket " aynı sayılır)
        await admin.PostFormAsync("/Surveys/SaveTemplate", "/Profile",
            ("id", "0"), ("name", $"  {ad.ToUpperInvariant()}  "));
        Assert.Contains("adında bir anket şablonu zaten var", await admin.GetHtmlAsync("/Surveys/Templates"));
        Assert.Single(_f.Query(db => db.SurveyTemplates.AsNoTracking().Where(t => t.Name == ad).ToList()));

        // Boş soru metni
        await admin.PostFormAsync("/Surveys/AddQuestion", "/Profile",
            ("templateId", templateId.ToString()), ("text", " "));
        Assert.Contains("Soru metni boş olamaz.", await admin.GetHtmlAsync($"/Surveys/Questions/{templateId}"));

        // Soru uzunluğu (MaxQuestionLength = 200)
        await admin.PostFormAsync("/Surveys/AddQuestion", "/Profile",
            ("templateId", templateId.ToString()),
            ("text", new string('b', SurveyTemplateRules.MaxQuestionLength + 1)));
        Assert.Contains($"Soru en fazla {SurveyTemplateRules.MaxQuestionLength} karakter olabilir.",
            await admin.GetHtmlAsync($"/Surveys/Questions/{templateId}"));

        // Aynı soru iki kez eklenemez
        await SoruEkleAsync(admin, templateId, "Tek soru yeterli mi?");
        await admin.PostFormAsync("/Surveys/AddQuestion", "/Profile",
            ("templateId", templateId.ToString()), ("text", "  tek soru yeterli mi?  "));
        Assert.Contains("Bu soru şablonda zaten var.", await admin.GetHtmlAsync($"/Surveys/Questions/{templateId}"));
        Assert.Single(Sorular(templateId));

        // Şablon yönetimi yalnızca yöneticide: destek personeli göremez
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var r = await agent.Client.GetAsync("/Surveys/Templates");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/Dashboard", r.Location());
    }

    [Fact]
    public async Task K12c_aktif_sablonun_son_aktif_sorusu_kapatilamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        // Seed şablonu aktif ve üç sorulu: ikisini kapat, üçüncüsü kapanmasın
        var sorular = Sorular(SeedTemplateId);
        try
        {
            await admin.PostFormAsync("/Surveys/ToggleQuestion", "/Profile", ("id", sorular[0].Id.ToString()));
            await admin.PostFormAsync("/Surveys/ToggleQuestion", "/Profile", ("id", sorular[1].Id.ToString()));
            Assert.Single(Sorular(SeedTemplateId), q => q.IsActive);

            await admin.PostFormAsync("/Surveys/ToggleQuestion", "/Profile", ("id", sorular[2].Id.ToString()));

            // Şablon "aktif ama sorusuz" kalmamalı: anketi durdurmanın yolu
            // soruyu değil şablonu pasifleştirmek
            Assert.True(Sorular(SeedTemplateId).Single(q => q.Id == sorular[2].Id).IsActive);
            Assert.Contains("Anketi durdurmak için soruyu değil şablonu pasifleştirin.",
                await admin.GetHtmlAsync($"/Surveys/Questions/{SeedTemplateId}"));
        }
        finally
        {
            SeedSablonunuGeriAlAsync();
        }
    }

    // ───── K-13: aktifleştirme ──────────────────────────────────────────

    [Fact]
    public async Task K13_iki_sablon_ayni_anda_aktif_olamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Ikinci Aktif {Ek()}";
        var templateId = await SablonAcAsync(admin, ad);

        try
        {
            // Seed şablonu aktifken ikincisi aktif EDİLEMEZ
            await admin.PostFormAsync("/Surveys/Activate", "/Profile", ("id", templateId.ToString()));
            Assert.False(Sablon(templateId).IsActive);
            Assert.True(Sablon(SeedTemplateId).IsActive);

            var html = await admin.GetHtmlAsync($"/Surveys/Questions/{templateId}");
            Assert.Contains("Aynı anda yalnızca bir anket şablonu aktif olabilir", html);
            Assert.Contains("önce onu pasifleştirin", html);
            Assert.Equal(1, _f.Query(db => db.SurveyTemplates.Count(t => t.IsActive)));

            // Önce diğerini pasifleştir
            await admin.PostFormAsync("/Surveys/Deactivate", "/Profile", ("id", SeedTemplateId.ToString()));
            Assert.False(Sablon(SeedTemplateId).IsActive);

            // Sorusu olmayan şablon da aktif edilemez: portalda anket formu
            // hiç görünmezdi, yönetici ise "anket açık" sanırdı
            await admin.PostFormAsync("/Surveys/Activate", "/Profile", ("id", templateId.ToString()));
            Assert.False(Sablon(templateId).IsActive);
            Assert.Contains("Şablonun aktif sorusu yok.",
                await admin.GetHtmlAsync($"/Surveys/Questions/{templateId}"));
            Assert.Equal(0, _f.Query(db => db.SurveyTemplates.Count(t => t.IsActive)));

            await SoruEkleAsync(admin, templateId, "Yeni şablonun sorusu?");

            await admin.PostFormAsync("/Surveys/Activate", "/Profile", ("id", templateId.ToString()));
            Assert.True(Sablon(templateId).IsActive);
            Assert.Equal(1, _f.Query(db => db.SurveyTemplates.Count(t => t.IsActive)));

            // Zaten aktif şablon ikinci kez aktif edilemez
            await admin.PostFormAsync("/Surveys/Activate", "/Profile", ("id", templateId.ToString()));
            Assert.Contains("Şablon zaten aktif.", await admin.GetHtmlAsync("/Surveys/Templates"));

            // Zaten pasif şablon ikinci kez pasifleştirilemez
            await admin.PostFormAsync("/Surveys/Deactivate", "/Profile", ("id", SeedTemplateId.ToString()));
            Assert.Contains("Şablon zaten pasif.", await admin.GetHtmlAsync("/Surveys/Templates"));
        }
        finally
        {
            SeedSablonunuGeriAlAsync();
        }
    }

    // Aktif şablon değişince DEVAM EDEN anket (çözülmüş ama doldurulmamış
    // talep) ne oluyor: pencere kapanmıyor, form YENİ şablonun sorularıyla
    // doluyor; toplanmış yanıtlar eski şablonda kalıyor.
    [Fact]
    public async Task K13b_aktif_sablon_degisince_devam_eden_anket_yeni_sorularla_doldurulur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var ek = Ek();
        var eskiTalep = await CozulmusTalepAsync(user, agent, $"Eski sablonla anket {ek}");
        var yeniTalep = await CozulmusTalepAsync(user, agent, $"Yeni sablonla anket {ek}");

        // Eski (seed) şablonla bir anket doldurulur
        await user.PostFormAsync($"/Portal/Feedback/{eskiTalep}", ("q1", "4"), ("q2", "4"), ("q3", "4"));
        Assert.Equal(SeedTemplateId,
            _f.Query(db => db.SurveyResponses.AsNoTracking().Single(r => r.TicketId == eskiTalep).TemplateId));

        var yeniSablon = await SablonAcAsync(admin, $"Devreye Giren Anket {ek}");
        try
        {
            var yeniSoru = await SoruEkleAsync(admin, yeniSablon, $"Yeni şablonun tek sorusu {ek}?");

            // Şablon değişimi: önce pasifleştir, sonra yenisini aktif et.
            // Pasifleştirme ekranı geçmişin korunduğunu söylüyor
            await admin.PostFormAsync("/Surveys/Deactivate", "/Profile", ("id", SeedTemplateId.ToString()));
            Assert.Contains("toplanmış değerlendirmeler raporlarda durmaya devam eder",
                await admin.GetHtmlAsync("/Surveys/Templates"));

            // Aktif şablon yokken portalda anket formu HİÇ görünmez (hata ekranı yok)
            var html = await user.GetHtmlAsync($"/Portal/Details/{yeniTalep}");
            Assert.DoesNotContain("Hizmeti değerlendirin", html);

            await admin.PostFormAsync("/Surveys/Activate", "/Profile", ("id", yeniSablon.ToString()));

            // Devam eden anket şimdi YENİ şablonun sorusunu gösteriyor
            html = await user.GetHtmlAsync($"/Portal/Details/{yeniTalep}");
            Assert.Contains("Hizmeti değerlendirin", html);
            Assert.Contains($"Yeni şablonun tek sorusu {ek}?", html);

            await user.PostFormAsync($"/Portal/Feedback/{yeniTalep}", ($"q{yeniSoru}", "5"));

            var yanit = _f.Query(db => db.SurveyResponses.AsNoTracking()
                .Include(r => r.Answers).Single(r => r.TicketId == yeniTalep));
            Assert.Equal(yeniSablon, yanit.TemplateId);
            Assert.Single(yanit.Answers);

            // Eski şablonla toplanan yanıt yerinde: şablonu pasifleştirmek
            // geçmişi silmiyor (DeleteBehavior.Restrict)
            Assert.Equal(SeedTemplateId,
                _f.Query(db => db.SurveyResponses.AsNoTracking().Single(r => r.TicketId == eskiTalep).TemplateId));
        }
        finally
        {
            SeedSablonunuGeriAlAsync();
        }
    }

    // ───── Doldurma süresi (TTL) ────────────────────────────────────────

    [Fact]
    public async Task K13c_suresi_gecen_anket_turkce_aciklamayla_reddedilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var ayar = _f.Services.GetRequiredService<IOptions<SurveySettings>>().Value;
        Assert.True(ayar.ExpiresAfterDays > 0, "TTL kapalıysa senaryo kurulamaz");

        var id = await CozulmusTalepAsync(user, agent, $"TTL gecen anket {Ek()}");

        // Davet, appsettings.json'daki süreden bir gün daha geriye çekilir
        var davet = DateTime.UtcNow.AddDays(-(ayar.ExpiresAfterDays + 1));
        Isle(db => db.Tickets.Single(t => t.Id == id).SurveyInvitedAt = davet);

        var r = await user.PostFormAsync($"/Portal/Feedback/{id}", ("q1", "5"), ("q2", "5"), ("q3", "5"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.False(_f.Query(db => db.SurveyResponses.Any(s => s.TicketId == id)));

        // Kullanıcı neyin olduğunu ve ne yapabileceğini okuyor: son tarih yazılı
        var beklenenTarih = AppTime.ToLocal(davet.AddDays(ayar.ExpiresAfterDays)).ToString("dd.MM.yyyy");
        var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.Contains($"Bu talebin değerlendirme süresi {beklenenTarih} tarihinde doldu.", html);
        Assert.Contains("yeni bir talep açabilirsiniz", html);
    }

    // ───── K-14: hatırlatma e-postası ───────────────────────────────────

    private SurveyReminderService Hatirlatici() => new(
        _f.Services.GetRequiredService<IServiceScopeFactory>(),
        _f.Services.GetRequiredService<IOptions<SurveySettings>>(),
        _f.Services.GetRequiredService<ILoggerFactory>().CreateLogger<SurveyReminderService>());

    // Hatırlatma gönderimi istek içinde YAPILMIYOR: NotificationService
    // kuyruğa (Notifications) yazıyor, gönderimi MessageQueueWorker yapıyor
    private int HatirlatmaSayisi(int ticketId) => _f.Query(db => db.Notifications
        .IgnoreQueryFilters().AsNoTracking()
        .Count(m => m.TicketId == ticketId
                    && m.Type == NotificationType.SurveyReminder
                    && m.Channel == NotificationChannel.Email));

    [Fact]
    public async Task K14_hatirlatma_gecikme_dolunca_bir_kez_gider()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var ayar = _f.Services.GetRequiredService<IOptions<SurveySettings>>().Value;
        var id = await CozulmusTalepAsync(user, agent, $"Hatirlatilacak talep {Ek()}");
        var job = Hatirlatici();

        // 1) Gecikme dolmadan: hiç hatırlatma yok (davet henüz yeni)
        Isle(db => db.Tickets.Single(t => t.Id == id).SurveyInvitedAt =
            DateTime.UtcNow.AddHours(-(ayar.ReminderAfterHours - 1)));

        await job.RunOnceAsync();
        Assert.Null(_f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id).SurveyReminderSentAt));
        Assert.Equal(0, HatirlatmaSayisi(id));

        // 2) Gecikme dolunca: bir hatırlatma kuyruğa girer
        Isle(db => db.Tickets.Single(t => t.Id == id).SurveyInvitedAt =
            DateTime.UtcNow.AddHours(-(ayar.ReminderAfterHours + 1)));

        Assert.True(await job.RunOnceAsync() >= 1);
        Assert.NotNull(_f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id).SurveyReminderSentAt));
        Assert.Equal(1, HatirlatmaSayisi(id));

        // 3) İkinci tur: aynı talebe ikinci e-posta GİTMEZ (SurveyReminderSentAt)
        await job.RunOnceAsync();
        Assert.Equal(1, HatirlatmaSayisi(id));

        // Mesaj içeriği Türkçe ve kalan süreyi söylüyor
        var mesaj = _f.Query(db => db.Notifications.IgnoreQueryFilters().AsNoTracking()
            .First(m => m.TicketId == id && m.Type == NotificationType.SurveyReminder));
        Assert.Contains("henüz değerlendirmediniz", mesaj.Message);
        Assert.Contains("Anketi doldurmak için", mesaj.Message);
        Assert.Contains("Değerlendirmenizi bekliyoruz", mesaj.Title);
    }

    [Fact]
    public async Task K14b_anketi_doldurulan_ve_suresi_gecen_talebe_hatirlatma_gitmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var ayar = _f.Services.GetRequiredService<IOptions<SurveySettings>>().Value;
        var ek = Ek();

        // (a) anketi doldurulmuş talep
        var dolduruldu = await CozulmusTalepAsync(user, agent, $"Anketi dolduruldu {ek}");
        await user.PostFormAsync($"/Portal/Feedback/{dolduruldu}", ("q1", "5"), ("q2", "5"), ("q3", "5"));
        Assert.True(_f.Query(db => db.SurveyResponses.Any(s => s.TicketId == dolduruldu)));

        // (b) doldurma süresi geçmiş talep: dolduramayacağı bir forma yollanmaz
        var suresiGecti = await CozulmusTalepAsync(user, agent, $"Anket suresi gecti {ek}");

        Isle(db =>
        {
            db.Tickets.Single(t => t.Id == dolduruldu).SurveyInvitedAt =
                DateTime.UtcNow.AddHours(-(ayar.ReminderAfterHours + 1));
            db.Tickets.Single(t => t.Id == suresiGecti).SurveyInvitedAt =
                DateTime.UtcNow.AddDays(-(ayar.ExpiresAfterDays + 1));
        });

        await Hatirlatici().RunOnceAsync();

        Assert.Equal(0, HatirlatmaSayisi(dolduruldu));
        Assert.Equal(0, HatirlatmaSayisi(suresiGecti));
        Assert.Null(_f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == dolduruldu).SurveyReminderSentAt));
        Assert.Null(_f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == suresiGecti).SurveyReminderSentAt));
    }

    [Fact]
    public async Task K14c_doldurulacak_anket_yoksa_hatirlatma_gitmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var ayar = _f.Services.GetRequiredService<IOptions<SurveySettings>>().Value;
        var id = await CozulmusTalepAsync(user, agent, $"Aktif sablon yok {Ek()}");

        Isle(db => db.Tickets.Single(t => t.Id == id).SurveyInvitedAt =
            DateTime.UtcNow.AddHours(-(ayar.ReminderAfterHours + 1)));

        try
        {
            await admin.PostFormAsync("/Surveys/Deactivate", "/Profile", ("id", SeedTemplateId.ToString()));

            // Aktif şablon yok: kullanıcıyı formun hiç görünmediği sayfaya yollamıyoruz
            Assert.Equal(0, await Hatirlatici().RunOnceAsync());
            Assert.Equal(0, HatirlatmaSayisi(id));
            Assert.Null(_f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id).SurveyReminderSentAt));
        }
        finally
        {
            SeedSablonunuGeriAlAsync();
        }
    }

    // ───── Pasifleştirilen sorunun eski cevapları ───────────────────────
    //
    // Soru SİLİNMİYOR, pasifleştiriliyor; bu kararın tek anlamı geçmiş
    // yanıtların korunması. Rapor pasif soruyu listelemezse yanıtlar
    // veritabanında durur ama ekranda KAYBOLUR.
    [Fact]
    public async Task K12d_pasiflestirilen_sorunun_eski_cevaplari_raporda_kalir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var id = await CozulmusTalepAsync(user, agent, $"Pasif soru raporu {Ek()}");
        await user.PostFormAsync($"/Portal/Feedback/{id}", ("q1", "5"), ("q2", "3"), ("q3", "1"));

        var kapatilan = Sorular(SeedTemplateId).Single(q => q.Id == 3);
        var cevapSayisi = _f.Query(db => db.SurveyAnswers.AsNoTracking().Count(a => a.QuestionId == 3));
        Assert.True(cevapSayisi > 0);

        try
        {
            await admin.PostFormAsync("/Surveys/ToggleQuestion", "/Profile", ("id", "3"));
            Assert.False(Sorular(SeedTemplateId).Single(q => q.Id == 3).IsActive);

            // Yanıtlar silinmiyor
            Assert.Equal(cevapSayisi,
                _f.Query(db => db.SurveyAnswers.AsNoTracking().Count(a => a.QuestionId == 3)));

            // ... ve SORU BAZLI RAPORDA görünmeye devam ediyor.
            // Karşılaştırma yalnızca o panelde: soru metni ve "pasif" kelimesi
            // sayfanın başka yerinde (TempData uyarısı) de geçiyor.
            var panel = SoruBazliPanel(await admin.GetHtmlAsync("/Surveys"));
            Assert.Contains(kapatilan.Text, panel);
            Assert.Contains("pasif soru", panel);

            // Aktif sorular da yerinde: rapor eksilmiyor
            foreach (var aktif in Sorular(SeedTemplateId).Where(q => q.IsActive))
                Assert.Contains(aktif.Text, panel);

            // Yeni anketlerde sorulmuyor: portal formunda yok
            var yeniTalep = await CozulmusTalepAsync(user, agent, $"Pasif soru sorulmaz {Ek()}");
            Assert.DoesNotContain(kapatilan.Text, await user.GetHtmlAsync($"/Portal/Details/{yeniTalep}"));
        }
        finally
        {
            SeedSablonunuGeriAlAsync();
        }
    }

    // "Soru bazında ortalama" panelinin gövdesi
    private static string SoruBazliPanel(string html)
    {
        var m = System.Text.RegularExpressions.Regex.Match(
            html, "Soru bazında ortalama.*?</table>",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(m.Success, "Soru bazında ortalama paneli bulunamadı");
        return m.Value;
    }

    // ───── Yardımcılar ──────────────────────────────────────────────────

    private async Task<int> CozulmusTalepAsync(TestBrowser user, TestBrowser agent, string baslik)
    {
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Anket senaryosu."),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", "2"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var id = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);

        r = await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        Assert.NotNull(_f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id).ResolvedAt));
        return id;
    }
}
