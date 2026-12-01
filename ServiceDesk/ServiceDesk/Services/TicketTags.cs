using System.Globalization;
using System.Text.RegularExpressions;

namespace ServiceDesk.Services;

// Talep etiketleri: virgülle ayrılmış, küçük harf, tekrarsız
public static class TicketTags
{
    public const int MaxTags = 10;
    public const int MaxTagLength = 30;
    private static readonly CultureInfo Tr = new("tr-TR");
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    // Küçük harf TÜRKÇE kuralla ("VPN" → "vpn", "İZİN" → "izin"), baştaki /
    // sondaki boşluklar atılır, ARADAKİ boşluklar teke indirilir.
    //
    // Aradaki boşluk da normalleştirilmezse "ağ   sorunu" ile "ağ sorunu"
    // iki ayrı etiket sayılıyordu: aynı etiket listeye iki kez giriyor,
    // raporda iki satır olarak görünüyordu. Aynı kural katalog adlarında
    // da uygulanıyor (CatalogRules.NormalizeName).
    public static string Normalize(string tag) => Spaces.Replace(tag, " ").Trim().ToLower(Tr);

    // "VPN, laptop ,vpn" → "vpn,laptop". Hata varsa error dolu döner.
    public static (string? Value, string? Error) Parse(string? input)
    {
        var list = (input ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Normalize)
            .Where(t => t.Length > 0)
            .Distinct()
            .ToList();

        if (list.Count > MaxTags) return (null, $"En fazla {MaxTags} etiket girilebilir.");
        if (list.Any(t => t.Length > MaxTagLength)) return (null, $"Bir etiket en fazla {MaxTagLength} karakter olabilir.");

        var value = string.Join(",", list);
        if (value.Length > 300) return (null, "Etiketlerin toplam uzunluğu 300 karakteri geçemez.");
        return (value.Length == 0 ? null : value, null);
    }
}
