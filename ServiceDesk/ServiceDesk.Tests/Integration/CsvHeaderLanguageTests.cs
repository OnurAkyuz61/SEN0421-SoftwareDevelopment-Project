using System.Text;
using ServiceDesk.Filters;
using ServiceDesk.Services;
using Xunit;

namespace ServiceDesk.Tests.Integration;

// İngilizce arayüzde (sd-lang=en çerezi) CSV başlık satırı İngilizce gelir;
// veri satırları ve varsayılan (Türkçe) davranış değişmez.
public class CsvHeaderLanguageTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;
    public CsvHeaderLanguageTests(ServiceDeskFactory factory) => _factory = factory;

    [Fact]
    public void Yalnizca_baslik_satiri_cevrilir()
    {
        var csv = "Konu;Durum;Bilinmeyen\r\nKonu;Durum;x\r\n";
        var en = CsvHeaderLanguageFilter.LocalizeHeader(csv);

        Assert.Equal("Subject;Status;Bilinmeyen\r\nKonu;Durum;x\r\n", en);
    }

    [Fact]
    public void Bilinen_butun_talep_listesi_basliklari_cevrilir()
    {
        var header = string.Join(';', TicketListCsv.Headers);
        var en = CsvHeaderLanguageFilter.LocalizeHeader(header);

        Assert.Equal("No;Subject;Type;Priority;Status;Category;Requester;Assignee;Team;Created;SLA Due;SLA Breach;Tags", en);
    }

    [Fact]
    public async Task Ingilizce_cerezle_talep_csv_basligi_ingilizce_gelir_cerezsiz_turkce_kalir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var tr = await IlkSatirAsync(admin, null);
        Assert.Equal(string.Join(';', TicketListCsv.Headers), tr);

        var en = await IlkSatirAsync(admin, "en");
        Assert.StartsWith("No;Subject;Type;Priority;Status", en);
    }

    private static async Task<string> IlkSatirAsync(TestBrowser b, string? lang)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/Tickets/ExportCsv");
        if (lang != null) req.Headers.Add("Cookie", $"{CsvHeaderLanguageFilter.CookieName}={lang}");
        var res = await b.Client.SendAsync(req);
        Assert.True(res.IsSuccessStatusCode, ((int)res.StatusCode).ToString());

        var bytes = await res.Content.ReadAsByteArrayAsync();
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes.Take(3).ToArray());
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        return text.Split('\n')[0].TrimEnd('\r');
    }
}
