using System.Globalization;
using System.Text;
using ServiceDesk.Models;

namespace ServiceDesk.Services;

// Talep listesi CSV dışa aktarımı (Türkçe Excel: ; ayırıcı + UTF-8 BOM).
public static class TicketListCsv
{
    public const char Separator = ';';
    public const int MaxRows = 50_000;

    public static readonly string[] Headers =
    {
        "No", "Konu", "Tür", "Öncelik", "Durum", "Kategori",
        "Talep Eden", "Atanan", "Ekip", "Oluşturma", "SLA Bitiş",
        "SLA İhlal", "Etiketler"
    };

    public sealed record Row(
        string Number,
        string Title,
        string Type,
        string Priority,
        string Status,
        string Category,
        string Requester,
        string Assignee,
        string Team,
        string CreatedAt,
        string SlaDueAt,
        string SlaBreached,
        string Tags);

    public static Row FromTicket(Ticket t) => new(
        Ui.TicketNo(t),
        t.Title,
        Ui.TypeText(t.Type),
        Ui.PriorityText(t.Priority),
        Ui.StatusText(t.Status),
        t.Category == null ? "" : Ui.CategoryText(t.Category),
        t.RequesterName,
        t.Assignee?.FullName ?? "",
        t.AssignedTeam?.Name ?? "",
        FormatLocal(t.CreatedAt),
        FormatLocal(t.SlaDueAt),
        t.IsSlaBreached ? "Evet" : "Hayır",
        t.Tags ?? "");

    // truncated: filtreye uyan satir sayisi MaxRows'u astigi icin liste
    // KESILDI. Dosyanin sonuna gorulebilir bir uyari satiri eklenir; aksi
    // halde kullanici elinde eksik bir listeyle calistigini anlamaz.
    public static string Build(IEnumerable<Row> rows, bool truncated = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(Separator, Headers.Select(Escape)));
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(Separator, new[]
            {
                r.Number, r.Title, r.Type, r.Priority, r.Status, r.Category,
                r.Requester, r.Assignee, r.Team, r.CreatedAt, r.SlaDueAt,
                r.SlaBreached, r.Tags
            }.Select(Escape)));
        }

        if (truncated) sb.AppendLine(TruncationRow(Headers.Length));
        return sb.ToString();
    }

    // Kesilme uyarisi satiri. Kolon sayisi baslikla ayni tutulur ki Excel
    // tabloyu bozmasin; uyari ilk hucrede durur.
    public static string TruncationNotice(int maxRows) =>
        $"UYARI: Liste {Number(maxRows)} satirda kesildi. Filtreyi daraltip "
        + "yeniden indirin, aksi halde eksik veriyle calisirsiniz.";

    internal static string TruncationRow(int columnCount, int maxRows = MaxRows)
    {
        var cells = new string[Math.Max(1, columnCount)];
        cells[0] = Escape(TruncationNotice(maxRows));
        for (var i = 1; i < cells.Length; i++) cells[i] = "";
        return string.Join(Separator, cells);
    }

    public static byte[] ToUtf8BomBytes(string csv) =>
        Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();

    // ───── ONDALIK AYIRICI ───────────────────────────────────────────────
    // Dosyalar Türkçe Excel için üretiliyor: alan ayırıcı ";" ve ondalık
    // ayırıcı ",". İkisi birbirine bağlı — ondalık nokta ile yazılırsa Türkçe
    // Excel hücreyi SAYI değil METİN olarak açar, toplama / grafik çalışmaz.
    // Alan ayırıcı ";" olduğu için virgül alanı bölmez.
    public static readonly CultureInfo ExcelCulture = CultureInfo.GetCultureInfo("tr-TR");

    public static string Number(decimal v, string format = "0.0") => v.ToString(format, ExcelCulture);

    public static string Number(double v, string format = "0.0") => v.ToString(format, ExcelCulture);

    public static string Number(int v) => v.ToString(CultureInfo.InvariantCulture);

    // Hücre bir sayı mı? Formül enjeksiyonu korumasında kullanılır: negatif
    // sayılar "-" ile başladığı için formül sanılıp başına kesme işareti
    // konmamalı. Hem Türkçe (virgüllü) hem değişmez (noktalı) biçim kabul
    // edilir; dosya Türkçe yazılır ama eski / dışarıdan gelen değerler de
    // sayı sayılsın.
    private static bool SayiMi(string v) =>
        double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
        || double.TryParse(v, NumberStyles.Float, ExcelCulture, out _);

    // ReportsController.Csv ile aynı: formül enjeksiyonu + ; / tırnak kaçışı
    public static string Escape(string v)
    {
        if (v.Length > 0 && "=+-@".Contains(v[0]) && !SayiMi(v))
            v = "'" + v;

        return v.IndexOfAny(new[] { Separator, '"', '\n', '\r' }) >= 0
            ? $"\"{v.Replace("\"", "\"\"")}\""
            : v;
    }

    private static string FormatLocal(DateTime utc) =>
        AppTime.ToLocal(utc).ToString("dd.MM.yyyy HH:mm");
}
