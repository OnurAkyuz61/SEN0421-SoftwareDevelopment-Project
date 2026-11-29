using System.Text.RegularExpressions;

namespace ServiceDesk.Services.Chatbot;

// KVKK: chatbot konuşma loglarına ve "Cevapsız sorular" kaydına e-posta
// adresi, telefon numarası gibi kişisel veriler açık yazılmaz.
//
//   e-posta                          → [e-posta]
//   10 ve daha fazla rakamlı numara  → [numara]   (telefon, TC kimlik no ...)
//
// Talep numarası (INC-2026-00042) 9 rakam içerdiği için maskelenmez.
public static class PiiMasker
{
    private static readonly Regex Email =
        new(@"[\w.+-]+@[\w-]+(\.[\w-]+)+", RegexOptions.Compiled);

    // Arada boşluk, tire, parantez olabilen rakam dizisi
    private static readonly Regex Number =
        new(@"\+?\d[\d\s\-()]{8,}\d", RegexOptions.Compiled);

    public static string Mask(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        var s = Email.Replace(text, "[e-posta]");
        return Number.Replace(s, m => m.Value.Count(char.IsDigit) >= 10 ? "[numara]" : m.Value);
    }
}
