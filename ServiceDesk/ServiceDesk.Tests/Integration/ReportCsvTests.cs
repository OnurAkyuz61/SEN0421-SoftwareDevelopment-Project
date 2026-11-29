using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// ───── RAPOR CSV DIŞA AKTARIMLARI (SDS-265 / 268 / 269) ──────────────────────
//
// CSV'ler gerçek HTTP isteğiyle indirilir ve BAYT düzeyinde kontrol edilir:
//   • UTF-8 BOM var mı (Excel dosyayı UTF-8 olarak açsın)
//   • alan ayırıcı noktalı virgül mü (Türkçe Excel kolonlara bölsün)
//   • Türkçe karakterler (ş ğ ı İ ö ç ü) bozulmuyor mu
//   • ondalık ayırıcı virgül mü (hücre metin değil SAYI olarak açılsın)
//   • hücrede ";" / tırnak / satır sonu varsa tırnaklama satırı kaydırmıyor mu
//
// Not: Türkçe yerel ayarda alan ayırıcı ";" ile ondalık ayırıcı "," birlikte
// gelir. ";" ile bölünen dosyada hücre "90.0" yazarsa Excel noktayı binlik
// ayırıcı sanar ve hücreyi metin bırakır — bu yüzden ondalık virgülle yazılır.
public class ReportCsvTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;

    public ReportCsvTests(ServiceDeskFactory factory) => _factory = factory;

    private static readonly byte[] Bom = { 0xEF, 0xBB, 0xBF };

    // Türkçe karakterlerin tamamı: küçük/büyük i sorunu dahil
    private const string TurkceOrnek = "Şğıİöçü ÇĞİÖŞÜ test";

    // ───── yardımcılar ───────────────────────────────────────────────────

    private async Task<(byte[] Bytes, string Text)> CsvIndirAsync(TestBrowser browser, string url)
    {
        var res = await browser.Client.GetAsync(url);
        Assert.True(res.IsSuccessStatusCode, $"{url} indirilemedi: {(int)res.StatusCode}");
        Assert.Equal("text/csv", res.Content.Headers.ContentType?.MediaType);

        var bytes = await res.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > Bom.Length, $"{url}: CSV boş geldi");

        // UTF-8 BOM
        Assert.Equal(Bom, bytes.Take(3).ToArray());

        // BOM'dan sonrası UTF-8 olarak çözülür
        var text = Encoding.UTF8.GetString(bytes, Bom.Length, bytes.Length - Bom.Length);
        return (bytes, text);
    }

    // Tırnakları gözeterek satırları böler: tırnak içindeki satır sonu
    // satırı bitirmez (RFC 4180). Böylece "kaç satır var" sorusu Excel'in
    // gördüğü gibi cevaplanır.
    private static List<string> MantiksalSatirlar(string csv)
    {
        var satirlar = new List<string>();
        var sb = new StringBuilder();
        var tirnakta = false;

        for (var i = 0; i < csv.Length; i++)
        {
            var c = csv[i];
            if (c == '"')
            {
                if (tirnakta && i + 1 < csv.Length && csv[i + 1] == '"') { sb.Append("\"\""); i++; continue; }
                tirnakta = !tirnakta;
                sb.Append(c);
                continue;
            }
            if (!tirnakta && (c == '\n' || c == '\r'))
            {
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                if (sb.Length > 0) satirlar.Add(sb.ToString());
                sb.Clear();
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) satirlar.Add(sb.ToString());
        return satirlar;
    }

    // Tırnak dışındaki ayırıcıları sayar (kolon sayısı)
    private static int KolonSayisi(string satir)
    {
        var tirnakta = false;
        var adet = 1;
        for (var i = 0; i < satir.Length; i++)
        {
            if (satir[i] == '"')
            {
                if (tirnakta && i + 1 < satir.Length && satir[i + 1] == '"') { i++; continue; }
                tirnakta = !tirnakta;
            }
            else if (satir[i] == ';' && !tirnakta) adet++;
        }
        return adet;
    }

    // ───── SDS-265: yönetim gözden geçirme CSV'si ────────────────────────

    [Fact]
    public async Task ManagementReviewCsv_bom_ayirici_turkce_karakter_ve_ondalik()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var (_, text) = await CsvIndirAsync(admin, "/Reports/ManagementReviewCsv");
        var satirlar = MantiksalSatirlar(text);

        // Başlık: beş kolon, noktalı virgülle
        Assert.Equal("Bölüm;Gösterge;Değer;Önceki Dönem;Değişim", satirlar[0]);
        Assert.All(satirlar, s => Assert.Equal(5, KolonSayisi(s)));

        // Türkçe karakterler bozulmamış (başlıktaki "Bölüm", "Gösterge", "Değişim")
        Assert.Contains("Bölüm", text);
        Assert.Contains("Değişim", text);
        Assert.DoesNotContain("�", text);   // UTF-8 çözülemeyen karakter yok

        // md. 9.3 girdilerinin bölümleri eksiksiz
        var bolumler = satirlar.Skip(1).Select(s => s.Split(';')[0].Trim('"')).Distinct().ToList();
        foreach (var beklenen in new[]
                 { "Dönem", "KPI", "Uygunsuzluk", "Anket", "Bilgi bankası", "Depolama", "Eskalasyon" })
            Assert.Contains(beklenen, bolumler);

        // Ondalık ayırıcı: en az bir KPI satırı virgüllü ondalık taşır,
        // hiçbiri noktalı ondalık taşımaz
        var kpiDegerleri = satirlar.Skip(1)
            .Where(s => s.StartsWith("KPI;"))
            .Select(s => s.Split(';')[2])
            .ToList();
        Assert.NotEmpty(kpiDegerleri);
        Assert.Contains(kpiDegerleri, d => d.Contains(','));
        Assert.All(kpiDegerleri, d => Assert.DoesNotContain(".", d));
    }

    [Fact]
    public async Task ManagementReviewCsv_hucrede_ayirici_ve_tirnak_satiri_kaydirmaz()
    {
        // Rapor metni kullanıcı verisinden geliyor: makale başlığı CSV'nin
        // "Gösterge" kolonuna düşüyor. İçinde ";" tırnak ve satır sonu olan
        // bir başlık satırı bölmemeli.
        var zorluBaslik = "Yazıcı; arıza \"acil\" durumu\nikinci satır";
        _factory.Query(db =>
        {
            var yazar = db.Users.First(u => u.Role == UserRole.Agent);
            db.KnowledgeArticles.Add(new KnowledgeArticle
            {
                Title = zorluBaslik,
                Body = "Kaçışlama testi için makale.",
                AuthorId = yazar.Id,
                Status = KnowledgeArticleStatus.Published,
                SubmittedById = yazar.Id,
                SubmittedAt = DateTime.UtcNow,
                ApprovedById = db.Users.First(u => u.Role == UserRole.Admin).Id,
                ApprovedAt = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
                UsedCount = 99          // "en çok kullanılan" listesine girsin
            });
            return db.SaveChanges();
        });

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var (_, text) = await CsvIndirAsync(admin, "/Reports/ManagementReviewCsv");

        // Başlık CSV'de tırnaklanmış olarak geçiyor
        Assert.Contains("\"Yazıcı; arıza \"\"acil\"\" durumu", text);

        // Ve bütün mantıksal satırlar hâlâ beş kolon: ne ";" ne satır sonu
        // kolonları kaydırmış
        var satirlar = MantiksalSatirlar(text);
        Assert.All(satirlar, s => Assert.Equal(5, KolonSayisi(s)));
    }

    // ───── SDS-268: aylık KPI CSV'si ─────────────────────────────────────

    [Fact]
    public async Task MonthlyKpiCsv_bom_ondalik_ve_filtreler()
    {
        // İki ay kurum geneli + bir ay birim bazlı snapshot
        _factory.Query(db =>
        {
            var birimId = db.Departments.OrderBy(d => d.Id).First().Id;
            db.KpiSnapshots.AddRange(
                Snapshot(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc), null, 10, 90.0m, 4.25m),
                Snapshot(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), null, 20, 95.5m, 3.5m),
                Snapshot(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), birimId, 7, 80.0m, 2.25m));
            return db.SaveChanges();
        });

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // ── kurum geneli ──
        var (_, kurum) = await CsvIndirAsync(admin, "/Dashboard/ExportMonthlyKpiCsv");
        var kurumSatir = MantiksalSatirlar(kurum);

        Assert.StartsWith("Dönem;Başlangıç;Bitiş;Birim", kurumSatir[0]);
        Assert.Equal(17, KolonSayisi(kurumSatir[0]));
        Assert.All(kurumSatir, s => Assert.Equal(17, KolonSayisi(s)));
        Assert.DoesNotContain("�", kurum);

        // Ondalık virgüllü: 90,0 / 95,5 / 4,25
        Assert.Contains("90,0", kurum);
        Assert.Contains("4,25", kurum);
        Assert.DoesNotContain("90.0", kurum);

        // Kurum geneli dosyada birim adı "Kurum geneli", birim satırı YOK
        Assert.Contains("Kurum geneli", kurum);
        Assert.Equal(2, kurumSatir.Count(s => s.Contains("Kurum geneli")));

        // ── months parametresi çıktıyı daraltır ──
        var (_, birAy) = await CsvIndirAsync(admin, "/Dashboard/ExportMonthlyKpiCsv?months=1");
        var birAySatir = MantiksalSatirlar(birAy);
        Assert.Equal(2, birAySatir.Count);                  // başlık + 1 satır
        Assert.True(kurumSatir.Count > birAySatir.Count, "months=1 çıktıyı daraltmadı");

        // ── departmentId parametresi çıktıyı daraltır ──
        var birimIdDeger = _factory.Query(db => db.Departments.OrderBy(d => d.Id).First().Id);
        var (_, birim) = await CsvIndirAsync(admin, $"/Dashboard/ExportMonthlyKpiCsv?departmentId={birimIdDeger}");
        var birimSatir = MantiksalSatirlar(birim);
        Assert.Equal(2, birimSatir.Count);                  // başlık + yalnızca o birimin satırı
        Assert.DoesNotContain("Kurum geneli", birim);
    }

    private static KpiSnapshot Snapshot(DateTime baslangic, int? birimId, int toplam, decimal slaUyum, decimal csat) =>
        new()
        {
            Period = KpiPeriod.Monthly,
            PeriodStart = baslangic,
            PeriodEnd = baslangic.AddMonths(1).AddDays(-1),
            DepartmentId = birimId,
            TotalTickets = toplam,
            ResolvedTickets = toplam - 1,
            BreachedTickets = 1,
            ReopenCount = 0,
            FirstResponseBreachedTickets = 1,
            FirstResponseComplianceRate = 92.5m,
            SlaComplianceRate = slaUyum,
            AvgResolutionHours = 3.5m,
            AvgFirstResponseHours = 1.25m,
            CsatAverage = csat,
            SurveyResponseCount = 4,
            CsatResponseRate = 50.0m,
            LowCsatCount = 1
        };

    // ───── SDS-269: personel efor CSV'si ────────────────────────────────

    [Fact]
    public async Task WorkMinutesCsv_toplamlar_ekranla_ayni_ve_ondalik_virgullu()
    {
        // Destek personeli iki talebe efor girer: 45 + 75 = 120 dk = 2,0 saat
        var (ticketId, agentId) = _factory.Query(db =>
        {
            var agent = db.Users.First(u => u.Role == UserRole.Agent);
            var talep = db.Tickets.IgnoreQueryFilters().First();
            return (talep.Id, agent.Id);
        });

        _factory.Query(db =>
        {
            var simdi = DateTime.UtcNow;
            db.TicketComments.AddRange(
                new TicketComment
                {
                    TicketId = ticketId, AuthorId = agentId, Body = "Yerinde kontrol: şğıİöçü",
                    IsInternal = true, WorkMinutes = 45, CreatedAt = simdi.AddHours(-2)
                },
                new TicketComment
                {
                    TicketId = ticketId, AuthorId = agentId, Body = "Parça değişimi yapıldı",
                    IsInternal = true, WorkMinutes = 75, CreatedAt = simdi.AddHours(-1)
                });
            return db.SaveChanges();
        });

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Ekran: toplam dakika ve saat
        var html = await admin.GetHtmlAsync("/Reports/WorkMinutes");
        Assert.Contains("120", html);

        var (_, text) = await CsvIndirAsync(admin, "/Reports/WorkMinutesCsv");
        var satirlar = MantiksalSatirlar(text);

        Assert.Equal("Personel;Ekip;Kayıt sayısı;Talep sayısı;Toplam (dk);Toplam (saat)", satirlar[0]);
        Assert.All(satirlar, s => Assert.Equal(6, KolonSayisi(s)));
        Assert.DoesNotContain("�", text);

        // Personel satırı: 2 kayıt, 1 talep, 120 dk, 2,0 saat
        var personelSatiri = satirlar.Skip(1).Single();
        var alanlar = personelSatiri.Split(';');
        Assert.Equal("2", alanlar[2]);        // kayıt sayısı
        Assert.Equal("1", alanlar[3]);        // talep sayısı
        Assert.Equal("120", alanlar[4]);      // toplam dakika — ekrandakiyle aynı
        Assert.Equal("2,0", alanlar[5]);      // toplam saat, Türkçe ondalık

        // Dakika toplamı saat gösterimiyle tutarlı
        var dakika = int.Parse(alanlar[4], CultureInfo.InvariantCulture);
        Assert.Equal(WorkMinutesReportPolicy.FormatHours(dakika), alanlar[5]);
    }

    [Fact]
    public async Task WorkMinutesCsv_personel_filtresi_ciktiyi_daraltir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Var olmayan bir personel id'si: rapor boş kalmalı (başlık dışında satır yok)
        var (_, bos) = await CsvIndirAsync(admin, "/Reports/WorkMinutesCsv?userId=999999");
        Assert.Single(MantiksalSatirlar(bos));

        // Ekranda da yönlendirici boş durum mesajı çıkmalı
        var html = await admin.GetHtmlAsync("/Reports/WorkMinutes?userId=999999");
        Assert.Contains("kayıt", html, StringComparison.OrdinalIgnoreCase);
    }

    // SDS-269: efor kaydı NOTUN tarihine göre dönemlere girer
    // (TicketComment.CreatedAt), talebin tarihine göre değil. Varsayılan
    // dönem son 30 gün.
    [Fact]
    public async Task WorkMinutes_tarih_araligi_ciktiyi_daraltir()
    {
        // 60 gün önce girilmiş efor: VARSAYILAN dönemin (son 30 gün) dışında.
        // Yöneticiye yazılıyor ki aynı sınıftaki 30 günlük testin tek satırlık
        // beklentisi bozulmasın.
        var adminId = _factory.UserIdOf(ServiceDeskFactory.Admin);
        var ticketId = _factory.Query(db => db.Tickets.IgnoreQueryFilters().First().Id);

        _factory.Query(db =>
        {
            db.TicketComments.Add(new TicketComment
            {
                TicketId = ticketId,
                AuthorId = adminId,
                Body = "Eski dönem eforu",
                IsInternal = true,
                WorkMinutes = 200,
                CreatedAt = DateTime.UtcNow.AddDays(-60)
            });
            return db.SaveChanges();
        });

        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Varsayılan dönem (son 30 gün): 60 gün önceki kayıt GÖRÜNMEZ
        var (_, varsayilan) = await CsvIndirAsync(admin, "/Reports/WorkMinutesCsv");
        Assert.DoesNotContain("200", varsayilan);

        // Aralık geriye çekilince kayıt GÖRÜNÜR
        var bas = DateTime.UtcNow.AddDays(-70).ToString("yyyy-MM-dd");
        var bit = DateTime.UtcNow.AddDays(-50).ToString("yyyy-MM-dd");
        var (_, genis) = await CsvIndirAsync(admin, $"/Reports/WorkMinutesCsv?from={bas}&to={bit}");

        var genisSatir = MantiksalSatirlar(genis);
        Assert.Single(genisSatir.Skip(1));                    // yalnızca o kayıt
        var alanlar = genisSatir[1].Split(';');
        Assert.Equal("200", alanlar[4]);                      // dakika
        Assert.Equal("3,3", alanlar[5]);                      // 200/60 = 3,33 → 3,3

        // Ve bu aralıkta 30 günlük kayıtlar görünmez
        Assert.DoesNotContain("120", genis);
    }

    [Fact]
    public async Task WorkMinutes_ekip_filtresi_ciktiyi_daraltir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var ekipId = _factory.Query(db => db.Users
            .Where(u => u.Email == ServiceDeskFactory.Agent.Email)
            .Select(u => u.TeamId)
            .First());
        Assert.NotNull(ekipId);

        // Var olmayan ekip: rapor boş
        var (_, bos) = await CsvIndirAsync(admin, "/Reports/WorkMinutesCsv?teamId=999999");
        Assert.Single(MantiksalSatirlar(bos));

        // Ekranda da yönlendirici mesaj
        var html = await admin.GetHtmlAsync("/Reports/WorkMinutes?teamId=999999");
        Assert.Contains("kayıt", html, StringComparison.OrdinalIgnoreCase);
    }

    // ───── Yetki: CSV uçları da korunuyor mu ────────────────────────────

    [Theory]
    [InlineData("/Reports/ManagementReviewCsv")]
    [InlineData("/Reports/WorkMinutesCsv")]
    [InlineData("/Dashboard/ExportMonthlyKpiCsv")]
    public async Task Rapor_csv_uclari_son_kullaniciya_kapali(string url)
    {
        using var user = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.User);

        var res = await user.Client.GetAsync(url);

        Assert.NotEqual("text/csv", res.Content.Headers.ContentType?.MediaType);
        Assert.True(res.StatusCode is System.Net.HttpStatusCode.Forbidden
                        or System.Net.HttpStatusCode.NotFound
                        or System.Net.HttpStatusCode.Redirect
                        or System.Net.HttpStatusCode.Found,
            $"{url}: son kullanıcı engellenmedi, dönen {(int)res.StatusCode}");
    }
}
