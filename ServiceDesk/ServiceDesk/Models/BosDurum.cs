namespace ServiceDesk.Models;

// BOŞ LİSTE VE HATA DURUMLARI (SDS-303)
//
// Liste ekranlarında üç ayrı durum var ve üçü AYNI metni veriyordu
// ("Kayıt bulunamadı"). Kullanıcı listenin gerçekten boş mu olduğunu, yoksa
// kendi filtresinin mi sonuç döndürmediğini anlayamıyordu:
//
//   1. KayitYok   → hiç kayıt yok. Ne yapılacağını söyler ve eyleme bağlar
//                   ("Yeni talep oluşturun" + düğme).
//   2. FiltreBos  → kayıt var ama filtreye uyan yok. Filtreyi temizleme
//                   bağlantısı verilir.
//   3. Hata       → veri getirilemedi. Yeniden deneme yolu gösterilir.
//
// Metin ve düğme tek yerde (Views/Shared/_EmptyState.cshtml) çizilir;
// ekranlar yalnızca hangi durumda olduklarını söyler.
public enum BosDurumTuru
{
    KayitYok,
    FiltreBos,
    Hata
}

public sealed class BosDurum
{
    public BosDurumTuru Tur { get; init; } = BosDurumTuru.KayitYok;

    public string Baslik { get; init; } = "";

    // Ne yapılacağını anlatan ikinci satır (boş bırakılabilir)
    public string? Aciklama { get; init; }

    // Bootstrap Icons sınıfı
    public string Ikon { get; init; } = "bi-inbox";

    public string? EylemMetni { get; init; }
    public string? EylemUrl { get; init; }
    public string EylemIkon { get; init; } = "bi-plus-lg";

    // Tabloda kullanılırken satırın kaç sütuna yayılacağı (0 = tablo değil)
    public int ColSpan { get; init; }

    /// <summary>Hiç kayıt yok: kullanıcıyı ilk kaydı oluşturmaya yönlendirir.</summary>
    public static BosDurum KayitYok(string baslik, string? aciklama = null,
                                    string ikon = "bi-inbox",
                                    string? eylemMetni = null, string? eylemUrl = null,
                                    string eylemIkon = "bi-plus-lg", int colSpan = 0) =>
        new()
        {
            Tur = BosDurumTuru.KayitYok,
            Baslik = baslik,
            Aciklama = aciklama,
            Ikon = ikon,
            EylemMetni = eylemMetni,
            EylemUrl = eylemUrl,
            EylemIkon = eylemIkon,
            ColSpan = colSpan
        };

    /// <summary>
    /// Filtre / arama sonucu boş: kaydın var olduğunu ama süzgece
    /// uymadığını söyler ve süzgeci temizleme yolunu verir.
    /// </summary>
    public static BosDurum FiltreBos(string ne, string? temizleUrl = null, int colSpan = 0) =>
        new()
        {
            Tur = BosDurumTuru.FiltreBos,
            Baslik = $"Seçtiğiniz filtrelere uyan {ne} bulunamadı.",
            Aciklama = "Farklı bir filtre deneyin ya da filtreleri temizleyip listenin tamamına bakın.",
            Ikon = "bi-funnel",
            EylemMetni = temizleUrl == null ? null : "Filtreleri temizle",
            EylemUrl = temizleUrl,
            EylemIkon = "bi-x-lg",
            ColSpan = colSpan
        };

    /// <summary>Veri getirilemedi.</summary>
    public static BosDurum Hata(string? aciklama = null, string? yenidenUrl = null, int colSpan = 0) =>
        new()
        {
            Tur = BosDurumTuru.Hata,
            Baslik = "Liste yüklenemedi.",
            Aciklama = aciklama ?? "Bağlantı ya da sunucu kaynaklı geçici bir sorun olabilir.",
            Ikon = "bi-exclamation-triangle",
            EylemMetni = yenidenUrl == null ? null : "Yeniden dene",
            EylemUrl = yenidenUrl,
            EylemIkon = "bi-arrow-clockwise",
            ColSpan = colSpan
        };
}
