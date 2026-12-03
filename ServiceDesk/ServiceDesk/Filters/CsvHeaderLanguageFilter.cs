using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ServiceDesk.Filters;

// CSV dışa aktarımlarında BAŞLIK SATIRININ dili.
//
// Arayüzde İngilizce seçiliyse (TR / EN düğmesi "sd-lang=en" çerezini yazar,
// bkz. wwwroot/js/i18n.js) indirilen CSV'nin ilk satırındaki kolon adları
// İngilizceye çevrilir. Veri satırlarına, sayı biçimine (Türkçe Excel için
// virgül) ve ayırıcıya dokunulmaz. Çerez yoksa ya da "tr" ise dosya aynen
// gider, yani varsayılan davranış ve mevcut testler değişmez.
//
// Tek yerde yapılır: her CSV ucu FileContentResult döndürdüğü için global
// bir sonuç süzgeci hepsini kapsar; yeni bir CSV ucu eklenirse başlıkları
// aşağıdaki sözlüğe eklemek yeterlidir.
public sealed class CsvHeaderLanguageFilter : IAsyncResultFilter
{
    public const string CookieName = "sd-lang";

    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        // Talep listesi (TicketListCsv)
        ["No"] = "No", ["Konu"] = "Subject", ["Tür"] = "Type", ["Öncelik"] = "Priority",
        ["Durum"] = "Status", ["Kategori"] = "Category", ["Talep Eden"] = "Requester",
        ["Atanan"] = "Assignee", ["Ekip"] = "Team", ["Oluşturma"] = "Created",
        ["SLA Bitiş"] = "SLA Due", ["SLA İhlal"] = "SLA Breach", ["Etiketler"] = "Tags",
        // Giriş denemeleri (LoginAttemptsCsv)
        ["Zaman"] = "Time", ["E-posta"] = "Email", ["Sonuç"] = "Result",
        ["Kullanıcı Id"] = "User Id", ["Kullanıcı"] = "User",
        // Aylık KPI (MonthlyKpiCsv)
        ["Dönem"] = "Period", ["Başlangıç"] = "Start", ["Bitiş"] = "End", ["Birim"] = "Department",
        ["Toplam talep"] = "Total requests", ["Çözülen"] = "Resolved", ["SLA ihlal"] = "SLA breaches",
        ["Yeniden açılma"] = "Reopened", ["İlk yanıt ihlal"] = "First response breaches",
        ["İlk yanıt SLA (%)"] = "First response SLA (%)", ["Çözüm SLA (%)"] = "Resolution SLA (%)",
        ["Ort. çözüm (saat)"] = "Avg. resolution (hours)", ["Ort. ilk yanıt (saat)"] = "Avg. first response (hours)",
        ["Memnuniyet"] = "Satisfaction", ["Anket yanıtı"] = "Survey responses",
        ["Yanıt oranı (%)"] = "Response rate (%)", ["Düşük puanlı"] = "Low-rated",
        // Eskalasyon raporu
        ["Tarih"] = "Date", ["Talep No"] = "Request No", ["Başlık"] = "Title", ["Seviye"] = "Level",
        ["Gecikme (dk)"] = "Delay (min)", ["İlgilenen"] = "Handler", ["Tetikleyen"] = "Triggered by",
        ["Yedek"] = "Backup", ["Öncelik Önce"] = "Priority Before", ["Öncelik Sonra"] = "Priority After",
        ["Not"] = "Note",
        // Uygunsuzluk raporu
        ["Kaynak"] = "Source", ["Toplam"] = "Total", ["Açık"] = "Open", ["İşlemde"] = "In Progress",
        ["Kapalı"] = "Closed", ["Kapanma Oranı (%)"] = "Closure Rate (%)",
        ["Ort. Kapanış (gün)"] = "Avg. Closing (days)", ["Zamanında Kapanan"] = "Closed On Time",
        ["Geciken"] = "Late", ["Termin Uyumu (%)"] = "On-Time Rate (%)",
        ["Termini Geçen Açık"] = "Overdue Open", ["Etkinliği Doğrulanan"] = "Effectiveness Verified",
        // Yönetim gözden geçirme
        ["Bölüm"] = "Section", ["Gösterge"] = "Indicator", ["Değer"] = "Value",
        ["Önceki Dönem"] = "Previous Period", ["Değişim"] = "Change",
        // Birim SLA uyumu
        ["Talep"] = "Requests", ["İhlal"] = "Breaches", ["SLA uyum %"] = "SLA compliance %",
        ["İlk yanıt ölçülen"] = "First response measured", ["İlk yanıt uyum %"] = "First response compliance %",
        // Personel efor
        ["Personel"] = "Staff", ["Kayıt sayısı"] = "Entries", ["Talep sayısı"] = "Requests",
        ["Toplam (dk)"] = "Total (min)", ["Toplam (saat)"] = "Total (hours)",
    };

    public static bool WantsEnglish(HttpContext http) =>
        string.Equals(http.Request.Cookies[CookieName], "en", StringComparison.OrdinalIgnoreCase);

    // CSV metninin yalnızca ilk satırını çevirir. Başlık hücreleri tırnaksız
    // yazılıyor; tırnaklı hücre gelirse tırnaklarıyla korunur.
    public static string LocalizeHeader(string csv)
    {
        var end = csv.IndexOf('\n');
        var header = end < 0 ? csv : csv[..end];
        var cr = header.EndsWith('\r');
        if (cr) header = header[..^1];

        var cells = header.Split(';').Select(c =>
        {
            var quoted = c.Length >= 2 && c[0] == '"' && c[^1] == '"';
            var text = quoted ? c[1..^1] : c;
            return English.TryGetValue(text, out var en) ? (quoted ? $"\"{en}\"" : en) : c;
        });

        var translated = string.Join(';', cells) + (cr ? "\r" : "");
        return end < 0 ? translated : translated + csv[end..];
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is FileContentResult file
            && file.ContentType.StartsWith("text/csv", StringComparison.OrdinalIgnoreCase)
            && WantsEnglish(context.HttpContext))
        {
            var bytes = file.FileContents;
            var bom = Encoding.UTF8.GetPreamble();
            var hasBom = bytes.Length >= 3 && bytes.AsSpan(0, 3).SequenceEqual(bom);
            var text = Encoding.UTF8.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
            var body = Encoding.UTF8.GetBytes(LocalizeHeader(text));

            context.Result = new FileContentResult(hasBom ? bom.Concat(body).ToArray() : body, file.ContentType)
            {
                FileDownloadName = file.FileDownloadName,
                LastModified = file.LastModified,
                EntityTag = file.EntityTag,
                EnableRangeProcessing = file.EnableRangeProcessing
            };
        }

        await next();
    }
}
