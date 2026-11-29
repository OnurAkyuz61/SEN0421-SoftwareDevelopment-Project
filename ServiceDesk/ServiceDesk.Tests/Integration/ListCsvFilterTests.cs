using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// ───── TALEP LİSTESİ VE GİRİŞ DENEMELERİ CSV'Sİ (SDS-270) ────────────────────
//
// En kolay bozulan şey: ekrandaki filtre ile CSV çıktısının AYNI kümeyi
// vermesi. İkisi de aynı yardımcıyı (FilteredTickets / FilteredLoginAttempts)
// çağırıyor ama biri değişip diğeri değişmeden kalabilir. Bu yüzden her filtre
// için ekrandaki satır sayısı ile CSV satır sayısı karşılaştırılıyor.
//
// Ayrıca bayt düzeyinde: UTF-8 BOM, ";" ayırıcı, Türkçe karakter, kaçışlama
// (";" tırnak, satır sonu), formül enjeksiyonu koruması ve tarihlerin
// Türkiye saatiyle yazılması.
public class ListCsvFilterTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;

    public ListCsvFilterTests(ServiceDeskFactory factory) => _factory = factory;

    private static readonly byte[] Bom = { 0xEF, 0xBB, 0xBF };

    // ───── ortak yardımcılar ────────────────────────────────────────────

    private async Task<string> CsvMetniAsync(TestBrowser b, string url)
    {
        var res = await b.Client.GetAsync(url);
        Assert.True(res.IsSuccessStatusCode, $"{url}: {(int)res.StatusCode}");
        Assert.Equal("text/csv", res.Content.Headers.ContentType?.MediaType);

        var bytes = await res.Content.ReadAsByteArrayAsync();
        Assert.Equal(Bom, bytes.Take(3).ToArray());          // UTF-8 BOM
        return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
    }

    // Tırnak içindeki satır sonunu satır sonu SAYMAZ (RFC 4180): Excel'in
    // gördüğü satır sayısı budur
    private static List<string> Satirlar(string csv)
    {
        var liste = new List<string>();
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
                if (sb.Length > 0) liste.Add(sb.ToString());
                sb.Clear();
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0) liste.Add(sb.ToString());
        return liste;
    }

    private static int Kolon(string satir)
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

    // Ekrandaki toplam kayıt sayısı: sayfalama çubuğunun üstündeki
    // "N kayıt · sayfa x / y" metninden okunur
    private static int EkrandakiToplam(string html)
    {
        var m = Regex.Match(html, @"(\d+)\s*kayıt");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    private bool _kuruldu;

    // Filtre denemeleri için bilinen bir veri kümesi. Sınıf içindeki testler
    // aynı veritabanını paylaştığı için bir kez kurulur.
    private void VeriKur()
    {
        if (_kuruldu) return;
        _kuruldu = true;

        if (_factory.Query(db => db.Tickets.IgnoreQueryFilters().Any(t => t.Title.StartsWith("CSV-")))) return;

        _factory.Query(db =>
        {
            var user = db.Users.First(u => u.Email == ServiceDeskFactory.User.Email);
            var agent = db.Users.First(u => u.Role == UserRole.Agent);
            var simdi = DateTime.UtcNow;
            var n = 0;

            Ticket T(string baslik, TicketStatus durum, Priority oncelik, TicketType tur, bool ihlal = false)
            {
                var t = new Ticket
                {
                    Title = baslik,
                    Description = "CSV filtre testi",
                    Type = tur,
                    Priority = oncelik,
                    CategoryId = 2,
                    RequesterId = user.Id,
                    RequesterName = user.FullName,
                    AssigneeId = agent.Id,
                    Status = durum,
                    ApprovalStatus = tur == TicketType.Change ? ApprovalStatus.Pending : ApprovalStatus.NotRequired,
                    CreatedAt = simdi.AddHours(-(++n)),
                    SlaDueAt = simdi.AddHours(12),
                    IsSlaBreached = ihlal
                };
                db.Tickets.Add(t);
                return t;
            }

            // Türkçe karakterli, filtrelenebilir talepler
            T("CSV-Şifre sıfırlama isteği", TicketStatus.New, Priority.High, TicketType.Incident);
            T("CSV-Yazıcı çalışmıyor ĞİÖÇÜ", TicketStatus.InProgress, Priority.High, TicketType.Incident, ihlal: true);
            T("CSV-Ağ bağlantısı yavaş", TicketStatus.InProgress, Priority.Low, TicketType.Incident);
            T("CSV-Lisans talebi", TicketStatus.New, Priority.Medium, TicketType.Change);
            T("CSV-Kapanmış kayıt", TicketStatus.Closed, Priority.Low, TicketType.Incident);

            // Kaçışlama tuzakları: ayırıcı, tırnak, satır sonu, baştaki boşluk,
            // formül enjeksiyonu
            T("CSV-Ayırıcı; içeren başlık", TicketStatus.New, Priority.Medium, TicketType.Incident);
            T("CSV-\"Tırnaklı\" başlık", TicketStatus.New, Priority.Medium, TicketType.Incident);
            T("CSV-Satır\nsonu içeren", TicketStatus.New, Priority.Medium, TicketType.Incident);
            T("  CSV-Baştaki boşluk", TicketStatus.New, Priority.Medium, TicketType.Incident);
            T("=HYPERLINK(\"http://kotu\";\"tikla\")", TicketStatus.New, Priority.Medium, TicketType.Incident);
            T("+1 CSV-arti ile baslayan", TicketStatus.New, Priority.Medium, TicketType.Incident);
            T("@CSV-at ile baslayan", TicketStatus.New, Priority.Medium, TicketType.Incident);

            db.SaveChanges();

            foreach (var t in db.Tickets.IgnoreQueryFilters().Where(x => x.Number == null).ToList())
                t.Number = Ui.BuildTicketNumber(t);
            return db.SaveChanges();
        });
    }

    // ───── SDS-270: talep listesi CSV'si ───────────────────────────────

    [Fact]
    public async Task TicketsCsv_bom_ayirici_turkce_karakter_ve_kolonlar()
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var csv = await CsvMetniAsync(admin, "/Tickets/ExportCsv");
        var satirlar = Satirlar(csv);

        // Başlık ve kolon sayısı
        Assert.Equal(string.Join(';', TicketListCsv.Headers), satirlar[0]);
        Assert.All(satirlar, s => Assert.Equal(TicketListCsv.Headers.Length, Kolon(s)));

        // Türkçe karakterler bozulmamış
        Assert.DoesNotContain("�", csv);
        Assert.Contains("Şifre sıfırlama", csv);
        Assert.Contains("ĞİÖÇÜ", csv);
        Assert.Contains("Oluşturma", satirlar[0]);
    }

    [Fact]
    public async Task TicketsCsv_kacislama_satir_kaydirmaz_ve_formulu_etkisizlestirir()
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var csv = await CsvMetniAsync(admin, "/Tickets/ExportCsv");
        var satirlar = Satirlar(csv);

        // Ayırıcı, tırnak ve satır sonu içeren başlıklar tırnaklanmış
        Assert.Contains("\"CSV-Ayırıcı; içeren başlık\"", csv);
        Assert.Contains("\"CSV-\"\"Tırnaklı\"\" başlık\"", csv);
        Assert.Contains("\"CSV-Satır\nsonu içeren\"", csv);

        // Formül enjeksiyonu: =, +, @ ile başlayan hücreler kesme işaretiyle
        // metne çevrilmiş (Excel formül olarak çalıştırmasın)
        Assert.Contains("'=HYPERLINK", csv);
        Assert.Contains("'+1 CSV-arti", csv);
        Assert.Contains("'@CSV-at", csv);

        // Hiçbir veri hücresi doğrudan formül karakteriyle başlamıyor
        foreach (var satir in satirlar.Skip(1))
            foreach (var hucre in HucreAyir(satir))
                Assert.False(hucre.Length > 0 && "=+@".Contains(hucre[0]),
                    $"Korunmamış formül hücresi: {hucre}");

        // Kolon sayısı her satırda aynı: kaçışlama satırı kaydırmadı
        Assert.All(satirlar, s => Assert.Equal(TicketListCsv.Headers.Length, Kolon(s)));
    }

    [Fact]
    public async Task TicketsCsv_tarihler_turkiye_saatiyle_yazilir()
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var csv = await CsvMetniAsync(admin, "/Tickets/ExportCsv?q=CSV-Şifre");
        var satirlar = Satirlar(csv);
        var hucreler = HucreAyir(satirlar[1]);

        // "Oluşturma" 10., "SLA Bitiş" 11. kolon (0 tabanlı 9 ve 10)
        var olusturmaMetni = hucreler[9];
        Assert.Matches(@"^\d{2}\.\d{2}\.\d{4} \d{2}:\d{2}$", olusturmaMetni);

        var olusturma = DateTime.ParseExact(olusturmaMetni, "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

        // Veritabanındaki UTC değer ile karşılaştır: CSV yerel saat olmalı
        var utc = _factory.Query(db => db.Tickets
            .IgnoreQueryFilters()
            .Where(t => t.Title.StartsWith("CSV-Şifre"))
            .Select(t => t.CreatedAt)
            .First());

        var beklenen = AppTime.ToLocal(utc);
        Assert.Equal(beklenen.ToString("dd.MM.yyyy HH:mm"), olusturmaMetni);

        // Türkiye UTC+3: ham UTC yazılmış olsaydı fark sıfır olurdu
        var fark = (olusturma - utc).TotalHours;
        Assert.True(Math.Abs(fark - 3) < 0.02 || Math.Abs(fark) < 0.02,
            $"Beklenmeyen saat farkı: {fark} saat");
        Assert.Equal(AppTime.ToLocal(utc).Hour, olusturma.Hour);
    }

    // ───── SDS-270: filtre ↔ CSV eşleşmesi ─────────────────────────────

    [Theory]
    [InlineData("")]                                   // filtresiz
    [InlineData("?status=New")]
    [InlineData("?status=InProgress")]
    [InlineData("?status=Closed")]
    [InlineData("?priority=High")]
    [InlineData("?priority=Low")]
    [InlineData("?type=Change")]
    [InlineData("?q=CSV-")]
    [InlineData("?q=Yazıcı")]
    [InlineData("?q=yazıcı")]                          // küçük harf
    [InlineData("?status=InProgress&priority=High")]   // iki filtre birlikte
    [InlineData("?status=New&priority=Medium&type=Incident")]
    [InlineData("?q=CSV-&status=New")]
    [InlineData("?q=bulunmayanbirmetin")]              // boş sonuç
    public async Task Tickets_ekran_ve_csv_ayni_kumeyi_verir(string sorgu)
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync("/Tickets" + sorgu);
        var ekranToplam = EkrandakiToplam(html);

        var csv = await CsvMetniAsync(admin, "/Tickets/ExportCsv" + sorgu);
        var csvSatir = Satirlar(csv).Count - 1;          // başlık düşülür

        Assert.Equal(ekranToplam, csvSatir);
    }

    // ───── SDS-270: giriş denemeleri CSV'si ────────────────────────────

    private bool _girisKuruldu;

    private void GirisDenemeleriKur()
    {
        if (_girisKuruldu) return;
        _girisKuruldu = true;

        _factory.Query(db =>
        {
            var simdi = DateTime.UtcNow;
            var n = 0;
            void Deneme(string eposta, LoginResult sonuc, string ip)
            {
                db.LoginAttempts.Add(new LoginAttempt
                {
                    Email = eposta,
                    Result = sonuc,
                    IpAddress = ip,
                    AttemptedAt = simdi.AddMinutes(-(++n))
                });
            }

            Deneme("başarılı@test.local", LoginResult.Success, "10.0.0.1");
            Deneme("başarılı@test.local", LoginResult.Success, "10.0.0.1");
            Deneme("hatalı@test.local", LoginResult.WrongPassword, "10.0.0.2");
            Deneme("hatalı@test.local", LoginResult.WrongPassword, "10.0.0.2");
            Deneme("kilitli@test.local", LoginResult.LockedOut, "10.0.0.3");
            Deneme("yok@test.local", LoginResult.UnknownEmail, "10.0.0.4");
            return db.SaveChanges();
        });
    }

    [Fact]
    public async Task LoginAttemptsCsv_bom_ayirici_turkce_karakter_ve_saat()
    {
        GirisDenemeleriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var csv = await CsvMetniAsync(admin, "/Users/ExportLoginAttemptsCsv");
        var satirlar = Satirlar(csv);

        Assert.Equal(string.Join(';', LoginAttemptsCsv.Headers), satirlar[0]);
        Assert.All(satirlar, s => Assert.Equal(LoginAttemptsCsv.Headers.Length, Kolon(s)));
        Assert.DoesNotContain("�", csv);
        Assert.Contains("Sonuç", satirlar[0]);
        Assert.Contains("başarılı@test.local", csv);

        // Zaman kolonu Türkiye saatiyle ve saniyeli
        var hucreler = HucreAyir(satirlar[1]);
        Assert.Matches(@"^\d{2}\.\d{2}\.\d{4} \d{2}:\d{2}:\d{2}$", hucreler[0]);

        var enYeniUtc = _factory.Query(db => db.LoginAttempts
            .OrderByDescending(l => l.AttemptedAt).Select(l => l.AttemptedAt).First());
        Assert.Equal(AppTime.ToLocal(enYeniUtc).ToString("dd.MM.yyyy HH:mm:ss"), hucreler[0]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?failedOnly=true")]
    [InlineData("?result=Success")]
    [InlineData("?result=WrongPassword")]
    [InlineData("?result=LockedOut")]
    [InlineData("?q=hatalı@test.local")]
    [InlineData("?q=10.0.0.2")]
    [InlineData("?q=hatalı@test.local&failedOnly=true")]
    [InlineData("?result=Success&failedOnly=true")]     // çelişen filtre: boş sonuç
    [InlineData("?q=hicbirseyebenzemez")]
    public async Task LoginAttempts_ekran_ve_csv_ayni_kumeyi_verir(string sorgu)
    {
        GirisDenemeleriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Ekran toplamı: ViewBag.Total "N kayıt" olarak yazılıyor
        var html = await admin.GetHtmlAsync("/Users/LoginAttempts" + sorgu);
        var ekranToplam = EkrandakiToplam(html);

        var csv = await CsvMetniAsync(admin, "/Users/ExportLoginAttemptsCsv" + sorgu);
        var csvSatir = Satirlar(csv).Count - 1;

        Assert.Equal(ekranToplam, csvSatir);
    }

    // ───── SDS-270: MaxRows kesilme uyarısı ────────────────────────────

    [Fact]
    public void Kesilme_uyarisi_dosyanin_sonuna_eklenir()
    {
        var satir = new TicketListCsv.Row("INC-1", "Konu", "Arıza", "Orta", "Yeni", "Kategori",
            "Talep eden", "Atanan", "Ekip", "01.01.2026 10:00", "02.01.2026 10:00", "Hayır", "");

        var kesilmemis = TicketListCsv.Build(new[] { satir });
        var kesilmis = TicketListCsv.Build(new[] { satir }, truncated: true);

        Assert.DoesNotContain("UYARI", kesilmemis);
        Assert.Contains("UYARI", kesilmis);
        Assert.Contains(TicketListCsv.MaxRows.ToString(CultureInfo.InvariantCulture), kesilmis);

        // Uyarı satırı kolon düzenini bozmaz
        var satirlar = Satirlar(kesilmis);
        Assert.All(satirlar, s => Assert.Equal(TicketListCsv.Headers.Length, Kolon(s)));
        Assert.Equal(3, satirlar.Count);                 // başlık + veri + uyarı
    }

    [Fact]
    public void Giris_denemeleri_kesilme_uyarisi_eklenir()
    {
        var satir = new LoginAttemptsCsv.Row("01.01.2026 10:00:00", "a@b.c", "Başarılı", "10.0.0.1", "1", "A B");

        var kesilmis = LoginAttemptsCsv.Build(new[] { satir }, truncated: true);

        Assert.Contains("UYARI", kesilmis);
        var satirlar = Satirlar(kesilmis);
        Assert.All(satirlar, s => Assert.Equal(LoginAttemptsCsv.Headers.Length, Kolon(s)));
    }

    [Fact]
    public async Task Ekranda_kesilme_uyarisi_sinirin_altinda_gosterilmez()
    {
        VeriKur();
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Test verisi MaxRows'un çok altında: uyarı çıkmamalı
        var html = await admin.GetHtmlAsync("/Tickets");
        Assert.DoesNotContain("satırda kesilir", html);
    }

    // Hücreleri ayırır (tırnak ve ikizlenmiş tırnak gözetilir)
    private static List<string> HucreAyir(string satir)
    {
        var hucreler = new List<string>();
        var sb = new StringBuilder();
        var tirnakta = false;

        for (var i = 0; i < satir.Length; i++)
        {
            var c = satir[i];
            if (c == '"')
            {
                if (tirnakta && i + 1 < satir.Length && satir[i + 1] == '"') { sb.Append('"'); i++; continue; }
                tirnakta = !tirnakta;
                continue;
            }
            if (c == ';' && !tirnakta) { hucreler.Add(sb.ToString()); sb.Clear(); continue; }
            sb.Append(c);
        }
        hucreler.Add(sb.ToString());
        return hucreler;
    }
}
