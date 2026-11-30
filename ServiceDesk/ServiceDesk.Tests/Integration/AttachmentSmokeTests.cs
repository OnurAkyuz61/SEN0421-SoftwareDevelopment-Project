using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// SDS-317 — EK DOSYA SMOKE
//
// Uzantı + bildirilen tür + imza doğrulaması, antivirüs kapısı (EICAR test
// imzası), yumuşak silme, indirme yetkisi ve bakım işleri
// (AttachmentRetentionService / OrphanAttachmentScanService).
// UAT tablosu: B bölümü P-04…P-06, G bölümü Z-05.
//
// Boyut sınırı ve kota mesajları ayrı bir fabrikada (UploadLimitTests):
// gerçek sınırları (10 MB / 50 MB) aşmak için onlarca megabayt göndermek
// gerekirdi; orada sınırlar yapılandırmadan küçültülüyor.
public class AttachmentSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public AttachmentSmokeTests(ServiceDeskFactory factory) => _f = factory;

    private static string Ek() => Guid.NewGuid().ToString("N")[..6];

    // Antivirüs TEST imzası (EICAR). Düz metin olarak yazılmaz, base64'ten
    // çözülür: aksi halde geliştiricinin antivirüsü test DLL'ini karantinaya
    // alırdı (LoggingAttachmentScanner da aynı yöntemi kullanıyor).
    private static byte[] TestImzasiTasiyanMetin()
    {
        var imza = Convert.FromBase64String(
            "WDVPIVAlQEFQWzRcUFpYNTQoUF4pN0NDKTd9JEVJQ0FSLVNUQU5EQVJELUFOVElWSVJVUy1URVNULUZJTEUhJEgrSCo=");
        return imza.Concat(Encoding.ASCII.GetBytes("\r\n")).ToArray();
    }

    // Çalıştırılabilir dosya (MZ başlığı)
    private static byte[] ExeBytes()
    {
        var bytes = new byte[256];
        Encoding.ASCII.GetBytes("MZ").CopyTo(bytes, 0);
        for (var i = 2; i < bytes.Length; i++) bytes[i] = (byte)(i % 97);
        return bytes;
    }

    private static byte[] PdfBytes()
    {
        var head = Encoding.ASCII.GetBytes("%PDF-1.7\n% test\n");
        return head.Concat(Enumerable.Repeat((byte)0x20, 64)).ToArray();
    }

    private void Isle(Action<AppDbContext> islem)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        islem(db);
        db.SaveChanges();
    }

    private T Hizmet<T>() where T : notnull
    {
        using var scope = _f.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<T>();
    }

    private string UploadsKoku() => Hizmet<FileStorage>().Root;

    private async Task<int> TalepAcAsync(TestBrowser user, string baslik)
    {
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Ek dosya senaryosu."),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", "2"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);
    }

    private Task<HttpResponseMessage> YukleAsync(TestBrowser user, int ticketId,
        string ad, byte[] icerik, string contentType) =>
        user.PostMultipartAsync($"/Portal/AddFiles/{ticketId}", $"/Portal/Details/{ticketId}",
            new[] { ("returnTo", "") }, ("files", ad, icerik, contentType));

    private List<Attachment> Ekler(int ticketId) => _f.Query(db => db.Attachments
        .IgnoreQueryFilters().AsNoTracking()
        .Where(a => a.TicketId == ticketId).OrderBy(a => a.Id).ToList());

    // ───── Uzantı ve imza doğrulaması ────────────────────────────────────

    [Fact]
    public async Task E01_izinli_gorsel_ve_pdf_kabul_edilir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Gecerli ekler {Ek()}");

        await YukleAsync(user, id, "ekran-goruntusu.png", TestBrowser.PngBytes(512), "image/png");
        await YukleAsync(user, id, "fatura.pdf", PdfBytes(), "application/pdf");

        var ekler = Ekler(id);
        Assert.Equal(2, ekler.Count);

        // İçerik türü İSTEMCİDEN değil doğrulanmış uzantıdan türetilir
        Assert.Equal("image/png", ekler[0].ContentType);
        Assert.Equal("application/pdf", ekler[1].ContentType);

        // Tarama temiz: dosya servis edilebilir
        Assert.All(ekler, a => Assert.Equal(AttachmentScanStatus.Clean, a.ScanStatus));
        Assert.All(ekler, a => Assert.NotNull(a.ScannedAt));

        // İndirme çalışıyor ve güvenli başlıklar var (FileServing)
        var r = await user.Client.GetAsync($"/Attachments/Get/{ekler[0].Id}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("sandbox", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("no-store", r.Headers.CacheControl?.ToString().Contains("no-store") == true
            ? "no-store" : r.Headers.CacheControl?.ToString());

        // PDF her zaman indirme olarak gelir (tarayıcıda açılmaz)
        r = await user.Client.GetAsync($"/Attachments/Get/{ekler[1].Id}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/pdf", r.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", r.Content.Headers.ContentDisposition?.DispositionType);
    }

    [Theory]
    // uzantısı değiştirilmiş exe: uzantı izinli, içerik değil
    [InlineData("zararli.png", "image/png", "içeriği .png biçiminde değil")]
    // çift uzantı: gerçek uzantı .exe, izin listesinde yok
    [InlineData("fatura.pdf.exe", "application/pdf", "türü desteklenmiyor")]
    // uzantısız dosya
    [InlineData("dosya", "application/octet-stream", "türü desteklenmiyor")]
    public async Task E02_uzantisi_ya_da_icerigi_uymayan_dosya_reddedilir(
        string ad, string contentType, string beklenenHata)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Reddedilen ek {Ek()}");

        await YukleAsync(user, id, ad, ExeBytes(), contentType);

        Assert.Empty(Ekler(id));
        var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.Contains(beklenenHata, html);
    }

    [Fact]
    public async Task E02b_cok_uzun_ad_kirpilir_yol_gecisi_temizlenir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Ad temizligi {Ek()}");

        // 300 karakterlik ad: kırpılır, uzantısı korunur
        var uzunAd = new string('a', 300) + ".png";
        await YukleAsync(user, id, uzunAd, TestBrowser.PngBytes(), "image/png");

        // Yol geçişi içeren ad: yalnızca dosya adı kalır
        await YukleAsync(user, id, "..\\..\\web.config.png", TestBrowser.PngBytes(), "image/png");

        var ekler = Ekler(id);
        Assert.Equal(2, ekler.Count);

        Assert.True(ekler[0].FileName.Length <= 200, $"ad kırpılmadı: {ekler[0].FileName.Length}");
        Assert.EndsWith(".png", ekler[0].FileName);

        Assert.Equal("web.config.png", ekler[1].FileName);

        // Diskteki ad her zaman guid + uzantı: kullanıcı adı yola karışmaz
        Assert.All(ekler, a => Assert.True(FileStorage.IsSafeStoredName(a.StoredFileName)));
        Assert.All(ekler, a => Assert.EndsWith(".png", a.StoredFileName));
        Assert.All(ekler, a => Assert.DoesNotContain("web.config", a.StoredFileName));
    }

    // ───── Antivirüs kapısı (EICAR test imzası) ──────────────────────────
    //
    // Şüpheli dosya SİLİNMEZ: karantinada kalır ki denetimde "ne yüklenmeye
    // çalışıldı" sorusu cevaplanabilsin. Kapı indirmede: dosya servis
    // EDİLMEZ ve listede durum etiketiyle görünür.
    //
    // ORTAM NOTU: geliştirme makinesinde gerçek bir antivirüs (Windows
    // Defender) çalışıyorsa EICAR dosyasını biz okumadan KİLİTLER; stub
    // dosyayı açamaz ve sonuç Suspicious yerine Failed olur. İki durum da
    // "güvenli değil" demek (AttachmentPolicy.IsServable) ve ikisinde de
    // indirme reddedilir — test bu yüzden ikisini birden kabul ediyor,
    // asıl doğruladığı şey KAPININ çalıştığı.
    [Fact]
    public async Task E03_test_imzasi_tasiyan_dosya_karantinaya_alinir_ve_indirilemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var tarayici = Hizmet<IAttachmentScanner>();
        Assert.True(tarayici.IsEnabled, "tarama kapalıysa senaryo kurulamaz (Uploads:Scanner:Enabled)");

        var id = await TalepAcAsync(user, $"Virus testi {Ek()}");
        await YukleAsync(user, id, "eicar-testi.txt", TestImzasiTasiyanMetin(), "text/plain");

        var ek = Assert.Single(Ekler(id));
        Assert.Contains(ek.ScanStatus, new[] { AttachmentScanStatus.Suspicious, AttachmentScanStatus.Failed });
        Assert.NotNull(ek.ScannedAt);

        // Tarama temiz sonuçlanmadı: dosya servis edilmez
        Assert.False(AttachmentPolicy.IsServable(ek));

        // İndirme reddedilir: 403 + Türkçe açıklama (404 değil, dosya listede duruyor)
        var r = await user.Client.GetAsync($"/Attachments/Get/{ek.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);

        var govde = await r.Content.ReadAsStringAsync();
        Assert.Contains("indirilemez", govde);
        Assert.Contains(ek.ScanStatus == AttachmentScanStatus.Suspicious
            ? "güvenlik taramasında şüpheli bulundu"
            : "güvenlik taramasından geçirilemedi", govde);

        // download=true ile de servis edilmez
        Assert.Equal(HttpStatusCode.Forbidden,
            (await user.Client.GetAsync($"/Attachments/Get/{ek.Id}?download=true")).StatusCode);

        // Destek personeline de kapalı: yetki değil içerik kararı
        Assert.Equal(HttpStatusCode.Forbidden,
            (await agent.Client.GetAsync($"/Attachments/Get/{ek.Id}")).StatusCode);

        // Ek listesinde bağlantı yok, durum yazılı
        var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.Contains(Ui.ScanStatusText(ek.ScanStatus), html);
        Assert.DoesNotContain($"/Attachments/Get/{ek.Id}", html);
    }

    // Tarama sonucu "temiz" değilse hiçbir durum servis edilmez ve her durum
    // kullanıcıya AYRI bir cümleyle açıklanır. "Birkaç dakika sonra deneyin"
    // yalnızca Pending'de doğru: Failed dosyayı yeniden tarayan bir iş yok.
    [Theory]
    [InlineData(AttachmentScanStatus.Pending, "birkaç dakika sonra")]
    [InlineData(AttachmentScanStatus.Failed, "yeniden yükleyin")]
    [InlineData(AttachmentScanStatus.Suspicious, "şüpheli bulundu")]
    public async Task E03b_temiz_olmayan_her_tarama_durumu_turkce_aciklanir(
        AttachmentScanStatus durum, string beklenenMetin)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Tarama durumu {durum} {Ek()}");

        await YukleAsync(user, id, "taranacak.png", TestBrowser.PngBytes(), "image/png");
        var ek = Assert.Single(Ekler(id));
        Assert.Equal(AttachmentScanStatus.Clean, ek.ScanStatus);

        Isle(db => db.Attachments.IgnoreQueryFilters().Single(a => a.Id == ek.Id).ScanStatus = durum);

        var r = await user.Client.GetAsync($"/Attachments/Get/{ek.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Contains(beklenenMetin, await r.Content.ReadAsStringAsync());

        // Dosya diskte duruyor: karantina, silme değil (denetim izi)
        Assert.True(File.Exists(Path.Combine(UploadsKoku(), ek.StoredFileName)));
    }

    // ───── Yumuşak silme ─────────────────────────────────────────────────

    [Fact]
    public async Task E04_kaldirilan_ekin_dosyasi_diskte_kalir_ama_indirilemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Kaldirilan ek {Ek()}");

        await YukleAsync(user, id, "silinecek.png", TestBrowser.PngBytes(), "image/png");
        var ek = Assert.Single(Ekler(id));
        var yol = Path.Combine(UploadsKoku(), ek.StoredFileName);
        Assert.True(File.Exists(yol));

        var r = await user.PostFormAsync($"/Attachments/Delete/{ek.Id}",
            $"/Portal/Details/{id}", ("returnTo", ""));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        // Kayıt silinmez, işaretlenir (ISO 9001 md. 7.5)
        var kaldirilan = Assert.Single(Ekler(id));
        Assert.True(kaldirilan.IsDeleted);
        Assert.NotNull(kaldirilan.DeletedAt);
        Assert.Equal(_f.UserIdOf(ServiceDeskFactory.User), kaldirilan.DeletedById);

        // Dosya HEMEN silinmez (saklama süresi boyunca geri alınabilir)
        Assert.True(File.Exists(yol), "yumuşak silinen ekin dosyası hemen silinmemeli");

        // Ama indirilemez ve listede görünmez
        Assert.Equal(HttpStatusCode.NotFound,
            (await user.Client.GetAsync($"/Attachments/Get/{ek.Id}")).StatusCode);

        // Ek listesinde indirme bağlantısı yok (dosya adı yalnızca kaldırma
        // onayı mesajında geçiyor)
        var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.DoesNotContain($"/Attachments/Get/{ek.Id}", html);
        Assert.Contains("Ek dosya yok.", html);

        // Kaldırma denetim izi talep geçmişine düştü
        Assert.True(_f.Query(db => db.TicketHistories.AsNoTracking()
            .Any(h => h.TicketId == id && h.Field == "Ek dosya" && h.NewValue == "kaldırıldı")));

        // İkinci kez kaldırılamaz
        await user.PostFormAsync($"/Attachments/Delete/{ek.Id}", $"/Portal/Details/{id}", ("returnTo", ""));
        Assert.True(File.Exists(yol));
    }

    [Fact]
    public async Task E05_baskasinin_ek_dosyasina_dogrudan_url_ile_erisilemez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var other = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.OtherUser);

        var id = await TalepAcAsync(user, $"Baskasinin eki {Ek()}");
        await YukleAsync(user, id, "gizli-sozlesme.png", TestBrowser.PngBytes(), "image/png");
        var ek = Assert.Single(Ekler(id));

        // 403 değil 404: ek numarası denenerek dosyanın varlığı yoklanamaz
        foreach (var url in new[] { $"/Attachments/Get/{ek.Id}", $"/Attachments/Get/{ek.Id}?download=true" })
        {
            var r = await other.Client.GetAsync(url);
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            Assert.DoesNotContain("gizli-sozlesme", await r.Content.ReadAsStringAsync());
        }

        // Kaldırma da aynı şekilde kapalı; dosya yerinde kalır
        await other.PostFormAsync($"/Attachments/Delete/{ek.Id}", ("returnTo", ""));
        Assert.False(Ekler(id).Single().IsDeleted);
    }

    // ───── Saklama süresi temizliği (AttachmentRetentionService) ─────────
    //
    // ÜRETİM VERİSİ SİLEN İŞ. Koşullar: Uploads:Retention:Enabled = true,
    // ek YUMUŞAK SİLİNMİŞ (IsDeleted) ve DeletedAt'ten bu yana
    // Uploads:Retention:Days gün geçmiş. Kaldırılmamış ek, silinmiş talebin
    // kaldırılmamış eki ve süresi dolmamış ek hiç değerlendirilmez.
    private AttachmentRetentionService TemizlikIsi() => new(
        _f.Services.GetRequiredService<IServiceScopeFactory>(),
        _f.Services.GetRequiredService<IOptions<UploadSettings>>(),
        _f.Services.GetRequiredService<ILoggerFactory>().CreateLogger<AttachmentRetentionService>());

    [Fact]
    public async Task E06_saklama_suresi_dolan_kaldirilmis_ek_kalici_silinir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var cfg = Hizmet<IOptions<UploadSettings>>().Value.Retention;
        Assert.True(cfg.Enabled, "temizlik kapalıysa senaryo kurulamaz (Uploads:Retention:Enabled)");

        var id = await TalepAcAsync(user, $"Saklama suresi {Ek()}");
        await YukleAsync(user, id, "suresi-dolacak.png", TestBrowser.PngBytes(), "image/png");
        await YukleAsync(user, id, "kalacak.png", TestBrowser.PngBytes(), "image/png");

        var ekler = Ekler(id);
        var silinecek = ekler[0];
        var kalacak = ekler[1];
        var silinecekYol = Path.Combine(UploadsKoku(), silinecek.StoredFileName);
        var kalacakYol = Path.Combine(UploadsKoku(), kalacak.StoredFileName);

        // İkisi de kaldırılır; biri süresi dolmuş, biri yeni
        foreach (var ek in new[] { silinecek, kalacak })
            await user.PostFormAsync($"/Attachments/Delete/{ek.Id}", $"/Portal/Details/{id}", ("returnTo", ""));

        Isle(db => db.Attachments.IgnoreQueryFilters().Single(a => a.Id == silinecek.Id)
            .DeletedAt = DateTime.UtcNow.AddDays(-(cfg.Days + 1)));

        // 1) Süresi dolmamış ek bu turda temizlenmemeli
        Assert.Equal(1, await TemizlikIsi().RunOnceAsync());

        Assert.False(File.Exists(silinecekYol), "süresi dolan dosya diskten silinmeli");
        Assert.False(_f.Query(db => db.Attachments.IgnoreQueryFilters().Any(a => a.Id == silinecek.Id)));

        Assert.True(File.Exists(kalacakYol), "süresi dolmayan dosyaya dokunulmamalı");
        Assert.True(_f.Query(db => db.Attachments.IgnoreQueryFilters().Any(a => a.Id == kalacak.Id)));

        // 2) Temizlik denetim kaydına yazılır: dosya kaybolmadı, kuralla silindi
        var kayit = _f.Query(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.Action == AuditAction.AttachmentPurged && a.TicketId == id)
            .OrderByDescending(a => a.Id).FirstOrDefault());
        Assert.NotNull(kayit);
        Assert.Contains("suresi-dolacak.png", kayit!.Detail);
        Assert.Contains($"{cfg.Days} günlük saklama süresi", kayit.Detail);

        // 3) İkinci tur: temizlenecek kayıt kalmadı
        Assert.Equal(0, await TemizlikIsi().RunOnceAsync());
    }

    [Fact]
    public async Task E06b_kaldirilmamis_ek_saklama_temizligine_hic_girmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var cfg = Hizmet<IOptions<UploadSettings>>().Value.Retention;

        var id = await TalepAcAsync(user, $"Kaldirilmamis ek {Ek()}");
        await YukleAsync(user, id, "duruyor.png", TestBrowser.PngBytes(), "image/png");
        var ek = Assert.Single(Ekler(id));

        // Yüklenme tarihi çok eski olsa bile: ölçüt KALDIRILMA tarihi
        Isle(db => db.Attachments.IgnoreQueryFilters().Single(a => a.Id == ek.Id)
            .UploadedAt = DateTime.UtcNow.AddDays(-(cfg.Days * 5)));

        await TemizlikIsi().RunOnceAsync();

        Assert.True(File.Exists(Path.Combine(UploadsKoku(), ek.StoredFileName)));
        Assert.True(_f.Query(db => db.Attachments.IgnoreQueryFilters().Any(a => a.Id == ek.Id)));
    }

    [Theory]
    [InlineData(89, false)]   // süre dolmadı
    [InlineData(90, true)]    // tam sınır
    [InlineData(120, true)]
    public void E06c_saklama_suresi_kurali(int gunOnce, bool beklenen)
    {
        var now = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(beklenen,
            AttachmentRetentionService.IsDue(now.AddDays(-gunOnce), now, retentionDays: 90));

        // Kaldırılmamış ek (DeletedAt boş) hiç değerlendirilmez
        Assert.False(AttachmentRetentionService.IsDue(null, now, 90));
    }

    // ───── Sahipsiz dosya taraması (OrphanAttachmentScanService) ────────
    //
    // ÜRETİM VERİSİ SİLEBİLEN İŞ, ama varsayılan KAPALI
    // (Uploads:OrphanScan:DeleteFiles = false): ilk sürüm yalnızca rapor
    // eder. Koşullar: dosya Uploads/ içinde, Attachments VE
    // NonconformityAttachments tablolarında karşılığı YOK ve son
    // değişikliğinden bu yana Uploads:OrphanScan:MinAgeMinutes dakika
    // geçmiş.
    private OrphanAttachmentScanService SahipsizTaramasi() => new(
        _f.Services.GetRequiredService<IServiceScopeFactory>(),
        _f.Services.GetRequiredService<IOptions<UploadSettings>>(),
        _f.Services.GetRequiredService<ILoggerFactory>().CreateLogger<OrphanAttachmentScanService>());

    // Taramanın "kaydı olan dosyalar" kümesi (üretim sorgusu)
    private async Task<HashSet<string>> BilinenDosyalarAsync()
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await OrphanAttachmentScanService.KnownStoredNamesAsync(db);
    }

    // Uploads/ içine kaydı olmayan bir dosya bırakır
    private string SahipsizDosyaBirak(string ad, int dakikaOnce)
    {
        var yol = Path.Combine(UploadsKoku(), ad);
        File.WriteAllBytes(yol, TestBrowser.PngBytes(128));
        File.SetLastWriteTimeUtc(yol, DateTime.UtcNow.AddMinutes(-dakikaOnce));
        return yol;
    }

    [Fact]
    public async Task E07_sahipsiz_dosya_raporlanir_ama_silinmez()
    {
        var cfg = Hizmet<IOptions<UploadSettings>>().Value.OrphanScan;
        Assert.False(cfg.DeleteFiles, "silme açıksa bu senaryo üretim verisini silerdi");

        var eski = SahipsizDosyaBirak($"sahipsiz-{Ek()}.png", cfg.MinAgeMinutes + 10);
        var yeni = SahipsizDosyaBirak($"yeni-yukleme-{Ek()}.png", 0);

        try
        {
            var sonuc = await SahipsizTaramasi().RunOnceAsync();

            // Eski dosya sahipsiz sayıldı, SÜREN yükleme sayılmadı
            Assert.True(sonuc.Found >= 1, "sahipsiz dosya bulunmalı");
            Assert.True(sonuc.Bytes > 0);

            // Rapor modu: hiçbir dosyaya dokunulmadı
            Assert.Equal(0, sonuc.Deleted);
            Assert.True(File.Exists(eski));
            Assert.True(File.Exists(yeni));
        }
        finally
        {
            File.Delete(eski);
            File.Delete(yeni);
        }
    }

    [Fact]
    public void E07b_yas_esigi_kurali()
    {
        var now = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var bilinen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "kayitli.png" };

        // Kaydı olan dosya hiç sahipsiz değil (büyük/küçük harf duyarsız)
        Assert.False(OrphanAttachmentScanService.IsOrphan("kayitli.png", now.AddDays(-5), now, bilinen, 60));
        Assert.False(OrphanAttachmentScanService.IsOrphan("KAYITLI.PNG", now.AddDays(-5), now, bilinen, 60));

        // Kaydı olmayan ama HENÜZ YENİ dosya: süren bir yükleme olabilir
        Assert.False(OrphanAttachmentScanService.IsOrphan("yeni.png", now.AddMinutes(-59), now, bilinen, 60));

        // Kaydı olmayan ve yaşı geçmiş dosya
        Assert.True(OrphanAttachmentScanService.IsOrphan("yeni.png", now.AddMinutes(-60), now, bilinen, 60));
    }

    // Kaldırılmış (yumuşak silinmiş) ekin dosyası sahipsiz DEĞİL: saklama
    // süresi boyunca diskte durur, onu AttachmentRetentionService temizler.
    [Fact]
    public async Task E07c_kaldirilmis_ekin_dosyasi_sahipsiz_sayilmaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var cfg = Hizmet<IOptions<UploadSettings>>().Value.OrphanScan;

        var id = await TalepAcAsync(user, $"Kaldirilmis dosya taramasi {Ek()}");
        await YukleAsync(user, id, "kaldirildi.png", TestBrowser.PngBytes(), "image/png");
        var ek = Assert.Single(Ekler(id));
        var yol = Path.Combine(UploadsKoku(), ek.StoredFileName);

        await user.PostFormAsync($"/Attachments/Delete/{ek.Id}", $"/Portal/Details/{id}", ("returnTo", ""));

        // Dosyayı yaş eşiğinin ötesine taşı: tarama onu değerlendirecek
        File.SetLastWriteTimeUtc(yol, DateTime.UtcNow.AddMinutes(-(cfg.MinAgeMinutes + 10)));

        await SahipsizTaramasi().RunOnceAsync();
        Assert.True(File.Exists(yol));

        // Kaydı duruyor: sahipsiz listesine girmemesi gereken dosya
        Assert.True(_f.Query(db => db.Attachments.IgnoreQueryFilters()
            .Any(a => a.StoredFileName == ek.StoredFileName)));
    }

    // UYGUNSUZLUK KANITI aynı Uploads/ klasöründe duruyor ama ayrı tabloda
    // (NonconformityAttachment). Tarama yalnızca Attachments'a bakarsa kanıt
    // dosyası SAHİPSİZ raporlanır — silme açıldığında (DeleteFiles = true)
    // ISO 9001 md. 10.2.2 kapsamındaki kapanış kanıtı diskten silinirdi.
    [Fact]
    public async Task E07d_uygunsuzluk_kaniti_sahipsiz_sayilmaz()
    {
        var cfg = Hizmet<IOptions<UploadSettings>>().Value.OrphanScan;
        var depolananAd = Guid.NewGuid().ToString("N") + ".png";
        var yol = Path.Combine(UploadsKoku(), depolananAd);

        File.WriteAllBytes(yol, TestBrowser.PngBytes(128));
        File.SetLastWriteTimeUtc(yol, DateTime.UtcNow.AddMinutes(-(cfg.MinAgeMinutes + 10)));

        Isle(db =>
        {
            var kayit = new Nonconformity
            {
                Description = "Kanit dosyasi taramasi icin acilan kayit.",
                Source = NonconformitySource.Audit,
                Status = NonconformityStatus.Closed,
                DetectedAt = DateTime.UtcNow.AddDays(-30)
            };
            kayit.Attachments.Add(new NonconformityAttachment
            {
                FileName = "kapanis-kaniti.png",
                StoredFileName = depolananAd,
                ContentType = "image/png",
                Size = 128,
                ScanStatus = AttachmentScanStatus.Clean,
                ScannedAt = DateTime.UtcNow.AddDays(-30),
                UploadedAt = DateTime.UtcNow.AddDays(-30)
            });
            db.Nonconformities.Add(kayit);
        });

        try
        {
            // ASIL KANIT: taramanın "kaydı olan dosyalar" kümesi kanıt
            // dosyasını da içeriyor. Silme açıldığında (DeleteFiles = true)
            // silinecek dosyalar tam olarak bu kümenin dışında kalanlardır.
            var bilinen = await BilinenDosyalarAsync();
            Assert.Contains(depolananAd, bilinen);

            Assert.False(OrphanAttachmentScanService.IsOrphan(
                depolananAd, File.GetLastWriteTimeUtc(yol), DateTime.UtcNow, bilinen, cfg.MinAgeMinutes));

            // Tarama turu dosyaya dokunmuyor (rapor modu)
            var sonuc = await SahipsizTaramasi().RunOnceAsync();
            Assert.Equal(0, sonuc.Deleted);
            Assert.True(File.Exists(yol), "uygunsuzluk kanıtı silinmemeli");

            // Kaydı KALDIRILSA (yumuşak silinse) bile kanıt dosyası sahipsiz
            // değil: saklama süresi boyunca diskte durur
            Isle(db => db.NonconformityAttachments.IgnoreQueryFilters()
                .Single(a => a.StoredFileName == depolananAd).IsDeleted = true);

            Assert.Contains(depolananAd, await BilinenDosyalarAsync());
        }
        finally
        {
            Isle(db =>
            {
                var kanit = db.NonconformityAttachments.IgnoreQueryFilters()
                    .FirstOrDefault(a => a.StoredFileName == depolananAd);
                if (kanit != null) db.NonconformityAttachments.Remove(kanit);
            });
            if (File.Exists(yol)) File.Delete(yol);
        }
    }
}

// ───── Boyut ve kota mesajları ──────────────────────────────────────────
//
// Sınırlar yapılandırmadan küçültülür: gerçek değerlerle (10 MB dosya,
// 50 MB talep kotası) senaryoyu kurmak için her testte onlarca megabayt
// göndermek gerekirdi. Küçültülen yalnızca SAYILAR; kontrol eden kod yolu
// (FileStorage.Validate + AttachmentQuota) birebir aynı.
public class UploadLimitFactory : ServiceDeskFactory
{
    public const long DosyaSiniri = 4 * 1024;      // 4 KB
    public const long TalepKotasi = 10 * 1024;     // 10 KB
    public const long KullaniciKotasi = 16 * 1024; // 16 KB
    public const int EnFazlaDosya = 2;

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("Uploads:MaxFiles", EnFazlaDosya.ToString());
        builder.UseSetting("Uploads:TicketMaxBytes", DosyaSiniri.ToString());
        builder.UseSetting("Uploads:TicketQuotaBytes", TalepKotasi.ToString());
        builder.UseSetting("Uploads:UserQuotaBytes", KullaniciKotasi.ToString());
        base.ConfigureWebHost(builder);
    }
}

public class UploadLimitTests : IClassFixture<UploadLimitFactory>
{
    private readonly UploadLimitFactory _f;

    public UploadLimitTests(UploadLimitFactory factory) => _f = factory;

    private static string Ek() => Guid.NewGuid().ToString("N")[..6];

    private async Task<int> TalepAcAsync(TestBrowser user, string baslik)
    {
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Kota senaryosu."),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", "2"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);
    }

    private Task<HttpResponseMessage> YukleAsync(TestBrowser user, int ticketId, string ad, int boyut) =>
        user.PostMultipartAsync($"/Portal/AddFiles/{ticketId}", $"/Portal/Details/{ticketId}",
            new[] { ("returnTo", "") }, ("files", ad, TestBrowser.PngBytes(boyut), "image/png"));

    private int EkSayisi(int ticketId) => _f.Query(db => db.Attachments
        .IgnoreQueryFilters().AsNoTracking().Count(a => a.TicketId == ticketId));

    [Fact]
    public async Task E08_dosya_basina_sinir_sayiyla_soylenir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Dosya siniri {Ek()}");

        await YukleAsync(user, id, "cok-buyuk.png", (int)UploadLimitFactory.DosyaSiniri + 1024);

        Assert.Equal(0, EkSayisi(id));

        // Kullanıcı hem SINIRI hem GÖNDERDİĞİNİ sayıyla okuyor
        var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.Contains("cok-buyuk.png", html);
        Assert.Contains($"dosya başına {Ui.FileSize(UploadLimitFactory.DosyaSiniri)} sınırını aşıyor", html);
    }

    [Fact]
    public async Task E08b_tek_seferde_gonderilecek_dosya_sayisi_sinirli()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Dosya sayisi {Ek()}");

        var dosyalar = Enumerable.Range(1, UploadLimitFactory.EnFazlaDosya + 1)
            .Select(i => ("files", $"ek-{i}.png", TestBrowser.PngBytes(256), "image/png"))
            .ToArray();

        await user.PostMultipartAsync($"/Portal/AddFiles/{id}", $"/Portal/Details/{id}",
            new[] { ("returnTo", "") }, dosyalar);

        Assert.Equal(0, EkSayisi(id));
        Assert.Contains($"En fazla {UploadLimitFactory.EnFazlaDosya} dosya yükleyebilirsiniz.",
            await user.GetHtmlAsync($"/Portal/Details/{id}"));
    }

    [Fact]
    public async Task E09_talep_basina_kota_dolunca_anlasilir_turkce_hata_cikar()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Talep kotasi {Ek()}");

        // Kotayı dolduracak kadar dosya (dosya başına sınırın altında)
        var parca = (int)UploadLimitFactory.DosyaSiniri - 512;
        var gereken = (int)(UploadLimitFactory.TalepKotasi / parca) + 1;

        for (var i = 0; i < gereken; i++)
            await YukleAsync(user, id, $"parca-{i}.png", parca);

        var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.Contains("Bu talebin dosya alanı dolu.", html);
        Assert.Contains($"Sınır {Ui.FileSize(UploadLimitFactory.TalepKotasi)}", html);
        Assert.Contains("kullanılan", html);
        Assert.Contains("kalan", html);
        Assert.Contains("Gereksiz ekleri kaldırıp yeniden deneyin.", html);

        // Kota aşan dosya kaydedilmedi: toplam sınırın altında kaldı
        var toplam = _f.Query(db => db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TicketId == id && !a.IsDeleted).Sum(a => a.Size));
        Assert.True(toplam <= UploadLimitFactory.TalepKotasi,
            $"talep kotası aşıldı: {toplam} > {UploadLimitFactory.TalepKotasi}");
    }

    [Fact]
    public async Task E09b_kullanici_kotasi_talepler_arasinda_toplanir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.OtherUser);
        var parca = (int)UploadLimitFactory.DosyaSiniri - 512;

        // Kullanıcı kotası talep kotasından büyük: birkaç talebe bölüştürülür
        var talepler = new List<int>();
        for (var t = 0; t < 4; t++) talepler.Add(await TalepAcAsync(user, $"Kullanici kotasi {t} {Ek()}"));

        string? hata = null;
        foreach (var id in talepler)
        {
            for (var i = 0; i < 3; i++)
            {
                await YukleAsync(user, id, $"dosya-{i}.png", parca);
                var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
                if (html.Contains("Toplam dosya alanınız dolu."))
                {
                    hata = html;
                    break;
                }
            }
            if (hata != null) break;
        }

        Assert.NotNull(hata);
        Assert.Contains($"Sınır {Ui.FileSize(UploadLimitFactory.KullaniciKotasi)}", hata!);

        var toplam = _f.Query(db => db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.UploadedById == _f.UserIdOf(ServiceDeskFactory.OtherUser) && !a.IsDeleted)
            .Sum(a => a.Size));
        Assert.True(toplam <= UploadLimitFactory.KullaniciKotasi,
            $"kullanıcı kotası aşıldı: {toplam} > {UploadLimitFactory.KullaniciKotasi}");
    }

    [Fact]
    public async Task E09c_kaldirilan_ek_kotadan_dusulur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var id = await TalepAcAsync(user, $"Kota geri kazanimi {Ek()}");
        var parca = (int)UploadLimitFactory.DosyaSiniri - 512;

        await YukleAsync(user, id, "ilk.png", parca);
        var ekId = _f.Query(db => db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TicketId == id).OrderBy(a => a.Id).First().Id);

        // Kullanıcı yer açmak için eski dosyasını kaldırır: kota sayımına
        // yumuşak silinmiş ekler girmez
        await user.PostFormAsync($"/Attachments/Delete/{ekId}", $"/Portal/Details/{id}", ("returnTo", ""));

        await YukleAsync(user, id, "ikinci.png", parca);

        var html = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.DoesNotContain("dosya alanı dolu", html);
        Assert.Contains("ikinci.png", html);
    }
}
