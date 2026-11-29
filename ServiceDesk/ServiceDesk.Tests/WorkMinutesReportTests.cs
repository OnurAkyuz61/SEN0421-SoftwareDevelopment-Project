using ServiceDesk.Services;

namespace ServiceDesk.Tests;

public class WorkMinutesReportTests
{
    [Fact]
    public void Summarize_yazara_gore_toplar_ve_siralar()
    {
        var entries = new[]
        {
            new WorkMinutesReportPolicy.Entry(1, 10, 30),
            new WorkMinutesReportPolicy.Entry(1, 10, 15),
            new WorkMinutesReportPolicy.Entry(1, 11, 20),
            new WorkMinutesReportPolicy.Entry(2, 10, 100),
        };
        var users = new Dictionary<int, (string, string?)>
        {
            [1] = ("Ali Veli", "IT"),
            [2] = ("Zeynep", "IT"),
        };

        var rows = WorkMinutesReportPolicy.Summarize(entries, users);

        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows[0].UserId); // 100 dk
        Assert.Equal(100, rows[0].TotalMinutes);
        Assert.Equal(1, rows[1].UserId);
        Assert.Equal(65, rows[1].TotalMinutes);
        Assert.Equal(3, rows[1].EntryCount);
        Assert.Equal(2, rows[1].TicketCount);
        Assert.Equal(1.1, rows[1].TotalHours);
    }

    [Fact]
    public void Totals_ozeti_dogru()
    {
        var rows = new[]
        {
            new WorkMinutesReportPolicy.Row(1, "A", null, 2, 1, 30),
            new WorkMinutesReportPolicy.Row(2, "B", "X", 1, 1, 90),
        };
        var s = WorkMinutesReportPolicy.Totals(rows, distinctTickets: 2);
        Assert.Equal(2, s.People);
        Assert.Equal(3, s.Entries);
        Assert.Equal(2, s.Tickets);
        Assert.Equal(120, s.TotalMinutes);
        Assert.Equal(2.0, s.TotalHours);
    }

    // SDS-269: CSV'deki "Toplam (saat)" kolonu Türkçe Excel'de sayı olarak
    // okunmalı, yani ondalık ayırıcı virgül olmalı (alan ayırıcı ";").
    [Theory]
    [InlineData(0, "0,0")]
    [InlineData(30, "0,5")]
    [InlineData(65, "1,1")]
    [InlineData(120, "2,0")]
    [InlineData(630, "10,5")]
    public void FormatHours_turkce_ondalik_ayirici_kullanir(int dakika, string beklenen)
    {
        var sonuc = WorkMinutesReportPolicy.FormatHours(dakika);

        Assert.Equal(beklenen, sonuc);
        Assert.DoesNotContain(".", sonuc);
        // Virgül alan ayırıcı olmadığı için kolonu bölmez
        Assert.DoesNotContain(";", sonuc);
    }

    // Dakika toplamı ile saat gösterimi aynı veriden gelmeli: ekranda ve
    // CSV'de aynı sayı yazsın (SDS-269 ekran / CSV eşleşmesi).
    [Fact]
    public void FormatHours_dakika_toplamiyla_tutarli()
    {
        var rows = new[]
        {
            new WorkMinutesReportPolicy.Row(1, "A", null, 2, 1, 45),
            new WorkMinutesReportPolicy.Row(2, "B", "X", 1, 1, 75),
        };
        var ozet = WorkMinutesReportPolicy.Totals(rows, distinctTickets: 2);

        Assert.Equal(120, ozet.TotalMinutes);
        Assert.Equal("2,0", WorkMinutesReportPolicy.FormatHours(ozet.TotalMinutes));
        // Satırların dakika toplamı özetle birebir aynı
        Assert.Equal(ozet.TotalMinutes, rows.Sum(r => r.TotalMinutes));
    }
}
