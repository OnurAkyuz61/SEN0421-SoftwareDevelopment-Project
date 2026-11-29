using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;
using Xunit.Abstractions;

namespace ServiceDesk.Tests.Integration;

// ───── LİSTE EKRANI PERFORMANS ÖLÇÜMÜ (SDS-354) ──────────────────────────────
//
// Her liste / rapor ekranını açar, sayfanın çalıştırdığı SQL komut sayısını ve
// süresini ölçer, sonucu markdown tablosu olarak yazar.
//
// Normal test koşusunda ATLANIR (PerfFactAttribute). Çalıştırmak için:
//   SERVICEDESK_PERF=1 dotnet test --filter ListPerformanceTests
//
// Çıktı: SERVICEDESK_PERF_OUT ile verilen dosya, verilmezse geçici klasörde
// servicedesk-perf.md. Ayrıca test çıktısına da yazılır.
public class ListPerformanceTests : IClassFixture<PerfFactory>
{
    private readonly PerfFactory _factory;
    private readonly ITestOutputHelper _out;

    public ListPerformanceTests(PerfFactory factory, ITestOutputHelper output)
    {
        _factory = factory;
        _out = output;
    }

    // Yönetici ekranları: (ad, url)
    private static readonly (string Ekran, string Url)[] YoneticiEkranlari =
    {
        ("Dashboard", "/Dashboard"),
        ("Talepler (liste)", "/Tickets"),
        ("Talepler (filtreli)", "/Tickets?status=InProgress&priority=High"),
        ("Talepler (arama)", "/Tickets?q=yazici"),
        ("Talepler (arşiv)", "/Tickets/Archived"),
        ("Kullanıcılar", "/Users"),
        ("Giriş denemeleri", "/Users/LoginAttempts"),
        ("Denetim kaydı", "/Audit"),
        ("Denetim (kritik)", "/Audit?criticalOnly=true"),
        ("Bildirimler", "/Notifications"),
        ("Bilgi bankası", "/Knowledge"),
        ("Bilgi bankası (arama)", "/Knowledge?q=vpn"),
        ("Uygunsuzluklar", "/Nonconformities"),
        ("Anket sonuçları", "/Surveys"),
        ("Rapor: eskalasyon", "/Reports/Escalations"),
        ("Rapor: uygunsuzluk", "/Reports/Nonconformities"),
        ("Rapor: yönetim gözden geçirme", "/Reports/ManagementReview"),
        ("Rapor: personel efor", "/Reports/WorkMinutes"),
        ("Rapor: makale kullanımı", "/Reports/KnowledgeUsage")
    };

    [PerfFact]
    public async Task Butun_liste_ekranlari_olculur()
    {
        var olcumler = new List<SayfaOlcum>();

        using var admin = await TestBrowser.LoginAsync(
            _factory.CreateBrowserClient(), _factory.Sms, PerfFactory.Admin, PerfFactory.AdminPassword);

        foreach (var (ekran, url) in YoneticiEkranlari)
            olcumler.Add(await PerfOlcer.OlcAsync(_factory, admin, ekran, url));

        // Portal son kullanıcının ekranı: kendi talepleri
        using var user = await TestBrowser.LoginAsync(
            _factory.CreateBrowserClient(), _factory.Sms, PerfFactory.User, PerfFactory.UserPassword);

        olcumler.Add(await PerfOlcer.OlcAsync(_factory, user, "Portal (taleplerim)", "/Portal"));

        Yaz(olcumler);

        // Ölçüm gerçekten yapıldı mı
        Assert.All(olcumler, o => Assert.True(o.Sorgu > 0, $"{o.Ekran}: sorgu sayılamadı"));
    }

    // Tek bir sayfanın çalıştırdığı SQL komutlarını dökmek için: hangi sorgu
    // tekrarlanıyor, nerede N+1 var sorusunu cevaplar.
    [PerfFact]
    public async Task Dashboard_sorgulari_dokulur()
    {
        using var admin = await TestBrowser.LoginAsync(
            _factory.CreateBrowserClient(), _factory.Sms, PerfFactory.Admin, PerfFactory.AdminPassword);

        await admin.Client.GetAsync("/Dashboard");       // ısınma

        _factory.Counter.Reset(collectText: true);
        await admin.Client.GetAsync("/Dashboard");
        var komutlar = _factory.Counter.Commands.ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"# /Dashboard — {komutlar.Count} SQL komutu");
        sb.AppendLine();
        for (var i = 0; i < komutlar.Count; i++)
        {
            sb.AppendLine($"## {i + 1}");
            sb.AppendLine("```sql");
            sb.AppendLine(komutlar[i].Trim());
            sb.AppendLine("```");
        }

        var klasor = Path.GetDirectoryName(CiktiDosyasi())!;
        Directory.CreateDirectory(klasor);
        var yol = Path.Combine(klasor, "dashboard-sorgulari.md");
        File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(true));
        _out.WriteLine($"Dashboard sorgu dökümü: {yol} ({komutlar.Count} komut)");

        Assert.NotEmpty(komutlar);
    }

    // SDS-354 duzeltmelerinden sonra panelin SAYILARI degismedi mi?
    //
    // Dashboard'daki sayaclar artik tek sorguda kosullu toplamla (SUM(CASE
    // WHEN ...)) hesaplaniyor. Bu test ayni degerleri ESKI yolla (her biri
    // ayri COUNT) veritabanindan okur ve ekranda yazilanla karsilastirir.
    // 1000 taleplik gercek veri uzerinde calistigi icin kosullu toplamin
    // dogru cevrildigini ve soft-delete suzgecinin kaybolmadigini kanitlar.
    [PerfFact]
    public async Task Dashboard_sayilari_eski_hesapla_ayni()
    {
        // Beklenen degerler: eski koddaki ayri ayri COUNT sorgularinin birebir karsiligi
        var beklenen = _factory.Query(db =>
        {
            var tickets = db.Tickets.AsNoTracking();
            var acik = tickets.Where(t => t.Status == TicketStatus.New
                                          || t.Status == TicketStatus.InProgress
                                          || t.Status == TicketStatus.WaitingForCustomer);
            return new
            {
                Toplam = tickets.Count(),
                Acik = acik.Count(),
                Atanmamis = acik.Count(t => t.AssigneeId == null),
                OnayBekleyen = tickets.Count(t => t.ApprovalStatus == ApprovalStatus.Pending),
                AcikIhlal = acik.Count(t => t.IsSlaBreached),
                Csat = db.SurveyAnswers.AsNoTracking().Select(a => (double)a.Score).DefaultIfEmpty().Average()
            };
        });

        using var admin = await TestBrowser.LoginAsync(
            _factory.CreateBrowserClient(), _factory.Sms, PerfFactory.Admin, PerfFactory.AdminPassword);

        var html = await admin.GetHtmlAsync("/Dashboard");

        // Sayaclarin bir kismi ic etiket tasir (MTTR ve CSAT'ta <small>),
        // bu yuzden icerik alinip etiketler temizlenir.
        var degerler = Regex.Matches(html, "<div class=\"value\">(.*?)</div>", RegexOptions.Singleline)
            .Select(m => Regex.Replace(m.Groups[1].Value, "<[^>]*>", " ").Trim())
            .ToList();

        Assert.True(degerler.Count >= 8, $"Panelde beklenen sayac sayisi bulunamadi: {degerler.Count}");

        // Gorunum sirasi: Acik, Atanmamis, Onay bekleyen, SLA ihlali,
        // ilk yanit uyumu, cozum uyumu, MTTR, CSAT
        Assert.Equal(beklenen.Acik.ToString(), degerler[0]);
        Assert.Equal(beklenen.Atanmamis.ToString(), degerler[1]);
        Assert.Equal(beklenen.OnayBekleyen.ToString(), degerler[2]);
        Assert.Equal(beklenen.AcikIhlal.ToString(), degerler[3]);

        // Toplam talep ipucu metninde yazar
        var toplam = Regex.Match(html, @"Toplam\s+(\d+)\s+talep");
        Assert.True(toplam.Success, "Toplam talep sayisi panelde bulunamadi");
        Assert.Equal(beklenen.Toplam, int.Parse(toplam.Groups[1].Value));

        // CSAT artik SQL AVG ile hesaplaniyor; iki ondalik basamakta ayni olmali
        // "4,33 / 5" bicimindeki hucreden yalnizca ilk sayi alinir
        var csatMetin = Regex.Match(degerler[7], @"[0-9]+([.,][0-9]+)?").Value.Replace(',', '.');
        Assert.True(double.TryParse(csatMetin, NumberStyles.Any, CultureInfo.InvariantCulture, out var csat),
            $"CSAT okunamadi: '{degerler[7]}'");
        Assert.Equal(Math.Round(beklenen.Csat, 2), csat, 2);

        _out.WriteLine($"Dashboard sayaclari eski hesapla ayni: toplam={beklenen.Toplam}, "
                       + $"acik={beklenen.Acik}, atanmamis={beklenen.Atanmamis}, "
                       + $"onay={beklenen.OnayBekleyen}, ihlal={beklenen.AcikIhlal}, "
                       + $"csat={csat}");
    }

    private static string CiktiDosyasi() =>
        Environment.GetEnvironmentVariable("SERVICEDESK_PERF_OUT") is { Length: > 0 } yol
            ? yol
            : Path.Combine(Path.GetTempPath(), "servicedesk-perf.md");

    private void Yaz(List<SayfaOlcum> olcumler)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"<!-- talep sayısı: {_factory.SeededTickets} · veritabanı: {PerfSettings.DatabaseName} -->");
        sb.AppendLine();
        sb.AppendLine("| Ekran | URL | Sorgu | Süre (ms) |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var o in olcumler)
            sb.AppendLine($"| {o.Ekran} | `{o.Url}` | {o.Sorgu} | {o.Ms:0.0} |");

        sb.AppendLine();
        sb.AppendLine($"Toplam sorgu: {olcumler.Sum(o => o.Sorgu)} · "
                      + $"en çok sorgu: {olcumler.OrderByDescending(o => o.Sorgu).First().Ekran} "
                      + $"({olcumler.Max(o => o.Sorgu)}) · "
                      + $"en yavaş: {olcumler.OrderByDescending(o => o.Ms).First().Ekran} "
                      + $"({olcumler.Max(o => o.Ms):0.0} ms)");

        var yol = CiktiDosyasi();
        Directory.CreateDirectory(Path.GetDirectoryName(yol)!);
        File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(true));

        _out.WriteLine($"Talep sayısı: {_factory.SeededTickets}");
        foreach (var o in olcumler) _out.WriteLine(o.ToString());
        _out.WriteLine($"Rapor: {yol}");
    }
}
