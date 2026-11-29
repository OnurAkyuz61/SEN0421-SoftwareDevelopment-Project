using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// ───── KPI AYLIK ÖZETİ ↔ DASHBOARD TUTARLILIĞI (SDS-268) ─────────────────────
//
// KpiService dönemsel ölçer (dönemde AÇILAN talepler), DashboardController ise
// TÜM zamanı gösterir. Bu yüzden iki ekranın sayıları normalde birbirine eşit
// OLMAK ZORUNDA DEĞİL — farklı soruları cevaplıyorlar.
//
// Bu test kapsamı eşitleyerek formülleri karşılaştırır: bütün talepler aynı
// ayda açılır, KPI o ay için üretilir. Kapsam aynı olduğunda iki hesabın
// birebir aynı sonucu vermesi gerekir; vermiyorsa formüller ayrı düşmüş olur.
//
// Her test sınıfı kendi bellek içi veritabanını alır (IClassFixture), bu yüzden
// Dashboard'ın "tüm zaman" görünümü de bu testin ürettiği veriden oluşur.
public class KpiDashboardConsistencyTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;

    public KpiDashboardConsistencyTests(ServiceDeskFactory factory) => _factory = factory;

    // Dakikası tam, ayın ortasında sabit bir referans an: ay sınırına
    // taşmasın ve çözüm süreleri tam dakika olsun (Dashboard MTTR'yi tam
    // dakikaya kırpıyor, KPI saat cinsinden ortalama alıyor — kesirli
    // saniyeler iki tarafta son haneyi oynatabilir)
    private static DateTime AyinOrtasi()
    {
        var bugun = AppTime.LocalToday;
        var yerel = new DateTime(bugun.Year, bugun.Month, 15, 10, 0, 0, DateTimeKind.Unspecified);
        return AppTime.ToUtc(yerel);
    }

    // Sınıftaki testler aynı fikstürü (ve aynı bellek içi veritabanını)
    // paylaşıyor; veri YALNIZCA BİR KEZ kurulur, yoksa her test üç talep daha
    // ekleyip beklenen değerleri kaydırır.
    private void VeriKur()
    {
        var baz = AyinOrtasi();

        var kurulduMu = _factory.Query(db => db.Tickets
            .IgnoreQueryFilters().Any(t => t.Title == "KPI A"));
        if (kurulduMu) return;

        _factory.Query(db =>
        {
            var user = db.Users.First(u => u.Email == ServiceDeskFactory.User.Email);
            var agent = db.Users.First(u => u.Role == UserRole.Agent);

            Ticket Talep(string baslik, DateTime acilis, DateTime? cozum, bool ihlal)
            {
                var t = new Ticket
                {
                    Title = baslik,
                    Description = "KPI tutarlılık testi",
                    Type = TicketType.Incident,
                    Priority = Priority.Medium,
                    CategoryId = 2,
                    RequesterId = user.Id,
                    RequesterName = user.FullName,
                    AssigneeId = agent.Id,
                    Status = cozum == null ? TicketStatus.InProgress : TicketStatus.Closed,
                    ApprovalStatus = ApprovalStatus.NotRequired,
                    CreatedAt = acilis,
                    ResolvedAt = cozum,
                    ClosedAt = cozum,
                    SlaDueAt = acilis.AddHours(24),
                    IsSlaBreached = ihlal,
                    SlaBreachedAt = ihlal ? acilis.AddHours(24) : null
                };
                db.Tickets.Add(t);
                return t;
            }

            // A: 120 dk'da çözülmüş, ihlal yok
            var a = Talep("KPI A", baz, baz.AddMinutes(120), ihlal: false);
            // B: 240 dk'da çözülmüş, SLA ihlali
            var b = Talep("KPI B", baz, baz.AddMinutes(240), ihlal: true);
            // C: açık, ihlal yok
            Talep("KPI C", baz, null, ihlal: false);

            db.SaveChanges();

            // Fabrikanın seed talebi de aynı aya alınır: iki tarafın kapsamı
            // birebir aynı olsun
            foreach (var t in db.Tickets.IgnoreQueryFilters().ToList())
                if (t.Number == null || t.CreatedAt < baz.AddDays(-5))
                    t.CreatedAt = baz;
            db.SaveChanges();

            foreach (var t in db.Tickets.IgnoreQueryFilters().Where(x => x.Number == null).ToList())
                t.Number = Ui.BuildTicketNumber(t);
            db.SaveChanges();

            // A talebine anket: 4 ve 5 → ortalama 4,5
            var sablon = db.SurveyTemplates.Include(x => x.Questions).First(x => x.IsActive);
            var sorular = sablon.Questions.Where(q => q.IsActive).Take(2).ToList();
            var cevap = new SurveyResponse
            {
                TicketId = a.Id,
                TemplateId = sablon.Id,
                SubmittedById = user.Id,
                CreatedAt = baz.AddHours(5)
            };
            cevap.Answers.Add(new SurveyAnswer { QuestionId = sorular[0].Id, Score = 4 });
            cevap.Answers.Add(new SurveyAnswer { QuestionId = sorular[1].Id, Score = 5 });
            db.SurveyResponses.Add(cevap);

            return db.SaveChanges();
        });
    }

    private async Task<KpiSnapshot> AylikOzetAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var kpi = scope.ServiceProvider.GetRequiredService<KpiService>();
        var gun = AppTime.ToLocal(AyinOrtasi());
        return await kpi.UpsertMonthlyAsync(gun.Year, gun.Month);
    }

    // Panodaki sayaçları HTML'den okur (Dashboard/Index.cshtml sırası:
    // Açık, Atanmamış, Onay bekleyen, SLA ihlali, ilk yanıt uyumu,
    // çözüm SLA uyumu, MTTR, CSAT)
    private static List<string> PanoDegerleri(string html) =>
        Regex.Matches(html, "<div class=\"value\">(.*?)</div>", RegexOptions.Singleline)
            .Select(m => Regex.Replace(m.Groups[1].Value, "<[^>]*>", " ").Trim())
            .ToList();

    private static double Sayi(string metin)
    {
        var temiz = Regex.Match(metin.Replace("%", ""), @"-?[0-9]+([.,][0-9]+)?").Value.Replace(',', '.');
        return double.Parse(temiz, NumberStyles.Any, CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Ayni_kapsamda_kpi_ozeti_ve_pano_ayni_sonucu_verir()
    {
        VeriKur();

        var snap = await AylikOzetAsync();

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var html = await admin.GetHtmlAsync("/Dashboard");
        var degerler = PanoDegerleri(html);
        Assert.True(degerler.Count >= 8, $"Panoda beklenen sayaçlar bulunamadı: {degerler.Count}");

        // ── Toplam talep ──
        var panoToplam = int.Parse(Regex.Match(html, @"Toplam\s+(\d+)\s+talep").Groups[1].Value);
        Assert.Equal(snap.TotalTickets, panoToplam);

        // ── Çözüm SLA uyumu (%) ── (pano: 6. sayaç)
        Assert.Equal((double)snap.SlaComplianceRate, Sayi(degerler[5]), 1);

        // ── İlk yanıt SLA uyumu (%) ── (pano: 5. sayaç)
        Assert.Equal((double)snap.FirstResponseComplianceRate, Sayi(degerler[4]), 1);

        // ── MTTR (saat) ── (pano: 7. sayaç)
        Assert.Equal((double)snap.AvgResolutionHours, Sayi(degerler[6]), 1);

        // ── CSAT ── (pano: 8. sayaç)
        Assert.Equal((double)snap.CsatAverage, Sayi(degerler[7]), 2);
    }

    // Beklenen değerleri elle hesaplayıp iki tarafı da ona karşı doğrular:
    // formüllerin ikisi birden yanlış olsa test yine yakalar
    [Fact]
    public async Task Beklenen_degerler_elle_hesapla_dogrulanir()
    {
        VeriKur();

        var snap = await AylikOzetAsync();

        // 4 talep (3 test + 1 seed), biri SLA ihlali → uyum %75
        Assert.Equal(4, snap.TotalTickets);
        Assert.Equal(1, snap.BreachedTickets);
        Assert.Equal(75.0m, snap.SlaComplianceRate);

        // 2 talep çözülmüş: 120 ve 240 dakika → ortalama 180 dk = 3,0 saat
        Assert.Equal(2, snap.ResolvedTickets);
        Assert.Equal(3.0m, snap.AvgResolutionHours);

        // Tek anket, iki cevap (4 ve 5) → CSAT 4,50
        Assert.Equal(1, snap.SurveyResponseCount);
        Assert.Equal(4.50m, snap.CsatAverage);

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var degerler = PanoDegerleri(await admin.GetHtmlAsync("/Dashboard"));

        Assert.Equal(75.0, Sayi(degerler[5]), 1);    // çözüm SLA uyumu
        Assert.Equal(3.0, Sayi(degerler[6]), 1);     // MTTR
        Assert.Equal(4.5, Sayi(degerler[7]), 2);     // CSAT
    }

    // Panodaki "SLA ihlali" sayacı ile KPI'daki BreachedTickets AYNI SORU
    // DEĞİL: pano yalnızca AÇIK ve süresi geçmiş talepleri sayar (ekrandaki
    // ipucu metni de bunu söylüyor), KPI ise dönemde açılan bütün talepler
    // içindeki ihlalleri sayar. Bu bilinçli fark; test onu sabitler ki
    // ileride "tutarsızlık" sanılıp yanlış tarafa çekilmesin.
    [Fact]
    public async Task Pano_sla_ihlali_sayaci_yalnizca_acik_talepleri_sayar()
    {
        VeriKur();

        var snap = await AylikOzetAsync();

        // Verideki tek ihlal KAPANMIŞ bir talepte (KPI B)
        Assert.Equal(1, snap.BreachedTickets);

        var acikIhlal = _factory.Query(db => db.Tickets
            .Count(t => t.IsSlaBreached
                        && (t.Status == TicketStatus.New
                            || t.Status == TicketStatus.InProgress
                            || t.Status == TicketStatus.WaitingForCustomer)));
        Assert.Equal(0, acikIhlal);

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var degerler = PanoDegerleri(await admin.GetHtmlAsync("/Dashboard"));

        // Pano 0 gösterir (açık ihlal yok), KPI 1 gösterir (dönemde 1 ihlal)
        Assert.Equal(0, Sayi(degerler[3]), 0);
        Assert.Equal(1, snap.BreachedTickets);

        // Buna karşılık UYUM ORANI iki tarafta aynı: ikisi de bütün
        // taleplerdeki ihlali kullanıyor
        Assert.Equal((double)snap.SlaComplianceRate, Sayi(degerler[5]), 1);
    }

    // Aylık özet CSV'si pano ve snapshot ile aynı değerleri taşır
    [Fact]
    public async Task Aylik_kpi_csv_pano_ve_snapshot_ile_ayni_degerleri_tasir()
    {
        VeriKur();
        var snap = await AylikOzetAsync();

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var res = await admin.Client.GetAsync("/Dashboard/ExportMonthlyKpiCsv");
        Assert.True(res.IsSuccessStatusCode);

        var bytes = await res.Content.ReadAsByteArrayAsync();
        var csv = System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        var satirlar = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.TrimEnd('\r')).ToList();
        var veri = satirlar.Last().Split(';');

        // Kolon sırası MonthlyKpiCsv.Headers ile aynı
        Assert.Equal(snap.TotalTickets.ToString(), veri[4]);
        Assert.Equal(snap.ResolvedTickets.ToString(), veri[5]);
        Assert.Equal(snap.BreachedTickets.ToString(), veri[6]);
        Assert.Equal(TicketListCsv.Number(snap.SlaComplianceRate), veri[10]);
        Assert.Equal(TicketListCsv.Number(snap.AvgResolutionHours), veri[11]);
        Assert.Equal(TicketListCsv.Number(snap.CsatAverage, "0.00"), veri[13]);

        // Ondalıklar Türkçe Excel biçiminde
        Assert.Equal("75,0", veri[10]);
        Assert.Equal("3,0", veri[11]);
        Assert.Equal("4,50", veri[13]);
    }
}
