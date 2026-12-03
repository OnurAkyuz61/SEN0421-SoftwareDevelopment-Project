using ServiceDesk.Models;
using ServiceDesk.Services.Search;
using Xunit.Abstractions;

namespace ServiceDesk.Tests;

// SDS-258 — CHATBOT CEVAP KALİTESİ TESTİ.
//
// Chatbot'un "cevap bulundu" kararı SearchService.ApplyAnswerRule'daki eşiğe
// bağlıdır: tek kelimelik soruda 1, diğerlerinde en az 2 anlamlı kelimenin
// (3+ harf, durak kelime değil) makalenin başlık / gövde / kategorisinde
// geçmesi gerekir. Bu test, geliştirme verisindeki makalelere benzeyen küçük
// bir bilgi bankası üzerinde 15 örnek soruyu çalıştırır ve her sonucu
// sınıflandırır:
//
//   DP  doğru pozitif  : beklenen makale ilk sırada geldi
//   DN  doğru negatif  : karşılığı olan makale yok, cevap da yok
//                        (soru "Cevapsız sorular" listesine düşer)
//   YP  yanlış pozitif : ilgisiz bir makale cevap olarak geldi
//   YN  yanlış negatif : karşılığı olan makale vardı ama eşik geçilemedi
//
// Ölçülen sonuçlar ve yorumları: docs/raporlar/chatbot-cevap-kalitesi.md
// Eşik ya da skor kuralı değişirse bu test hangi sorunun sonucunun
// değiştiğini gösterir; kayıt ve beklentiler birlikte güncellenmelidir.
//
// Not: test metinlerinde büyük "I / İ" harfi kullanılmadı. Bellekteki
// karşılaştırma (string.ToLower) makinenin kültürüne göre değiştiği için
// "İnternet" gibi bir kelime tr-TR ve en-US'te farklı sonuç verirdi.
public class ChatbotAnswerQualityTests
{
    public enum Sonuc { DP, DN, YP, YN }

    private const string Sifre = "Şifre sıfırlama adımları";
    private const string Yazici = "Yazıcı kağıt sıkışması giderme";
    private const string Vpn = "VPN bağlantı sorunları";
    private const string Degisiklik = "Değişiklik talebi nasıl açılır";
    private const string Outlook = "Outlook'ta e-posta gönderilemiyor";

    // Soru | beklenen makale (null: bilgi bankasında karşılığı yok) | ölçülen sonuç
    public static readonly (string Soru, string? Beklenen, Sonuc Olculen)[] Ornekler =
    {
        ("VPN bağlantım sürekli kopuyor",       Vpn,        Sonuc.DP),
        ("vpn",                                 Vpn,        Sonuc.DP),
        ("kağıt sıkışması nasıl giderilir",     Yazici,     Sonuc.DP),
        ("şifremi unuttum",                     Sifre,      Sonuc.DP),
        ("yeni şifre oluşturma",                Sifre,      Sonuc.DP),
        ("değişiklik talebi açmak istiyorum",   Degisiklik, Sonuc.DP),
        ("outlook e-posta gönderemiyorum",      Outlook,    Sonuc.DP),
        ("Yazıcıda kağıt sıkıştı",              Yazici,     Sonuc.YN),   // ek almış kelimeler tutmuyor
        ("şifre nasıl değiştirilir",            Sifre,      Sonuc.YN),   // yalnızca "şifre" tutuyor
        ("kablo bağlantı noktası kırıldı",      null,       Sonuc.YP),   // VPN makalesi geliyor
        ("internet çok yavaş",                  null,       Sonuc.DN),
        ("ekran kartı bozuldu",                 null,       Sonuc.DN),
        ("toplantı odası rezervasyonu",         null,       Sonuc.DN),
        ("disk temizliği nasıl yapılır",        null,       Sonuc.DN),   // makale var ama taslak
        ("talep durumu nedir",                  null,       Sonuc.DN),
    };

    private static readonly Category Hesap = new() { Id = 5, Name = "Hesap / Erişim" };
    private static readonly Category Donanim = new() { Id = 2, Name = "Donanım" };
    private static readonly Category Ag = new() { Id = 4, Name = "Ağ / internet" };
    private static readonly Category Eposta = new() { Id = 6, Name = "E-posta" };

    // Geliştirme verisindeki (DevDataSeeder) makaleler + iki ek makale
    private static readonly List<KnowledgeArticle> BilgiBankasi = new()
    {
        Makale(1, Sifre, Hesap,
            "1. Giriş ekranında 'Şifremi unuttum' bağlantısına tıklayın.\n" +
            "2. Kurumsal e-posta adresinizi girin.\n" +
            "3. Gelen bağlantıyla yeni şifrenizi belirleyin.\n" +
            "Şifre en az 10 karakter olmalı ve büyük/küçük harf ile rakam içermelidir."),
        Makale(2, Yazici, Donanim,
            "1. Yazıcıyı kapatın ve fişini çekin.\n" +
            "2. Arka kapağı açıp sıkışan kağıdı yırtmadan düz çekin.\n" +
            "3. Kağıt tepsisini çıkarıp kılavuzları kağıt boyutuna ayarlayın.\n" +
            "Sıkışma tekrar ederse besleme silindiri aşınmış olabilir, talep açın."),
        Makale(3, Vpn, Ag,
            "Bağlantı sık kopuyorsa:\n" +
            "1. Modem üzerinden değil doğrudan kablo ile deneyin.\n" +
            "2. VPN istemcisini güncelleyin.\n" +
            "3. Güç ayarlarında ağ kartının uyku moduna geçmesini kapatın.\n" +
            "Sorun sürerse bağlantı kaydıyla birlikte talep açın."),
        Makale(4, Degisiklik, null,
            "Mevcut bir hizmette kalıcı değişiklik isteyen talepler Değişiklik türünde açılır.\n" +
            "Talep yönetici onayından geçmeden işleme alınmaz.\n" +
            "Yüksek riskli değişiklikler iki ayrı onay gerektirir.\n" +
            "Talepte beklenen sonucu ve aciliyeti net yazın."),
        Makale(5, Outlook, Eposta,
            "1. Giden kutusunda bekleyen iletiyi silip yeniden gönderin.\n" +
            "2. Ek dosya boyutu 20 MB'ı geçmesin.\n" +
            "3. Şifrenizi yakın zamanda değiştirdiyseniz Outlook'u kapatıp yeniden açın."),
        Makale(6, "Disk temizliği", Donanim,
            "Disk temizliği aracı ile geçici dosyaları silin.", KnowledgeArticleStatus.Draft),
    };

    private readonly ITestOutputHelper _out;

    public ChatbotAnswerQualityTests(ITestOutputHelper output) => _out = output;

    private static KnowledgeArticle Makale(int id, string baslik, Category? kategori, string govde,
                                           KnowledgeArticleStatus durum = KnowledgeArticleStatus.Published) =>
        new()
        {
            Id = id, Title = baslik, Body = govde, Status = durum,
            Category = kategori, CategoryId = kategori?.Id
        };

    // Üretimdeki kuralın aynısı (SearchService.ApplyAnswerRule), veritabanı yerine listeye uygulanır
    private static List<KnowledgeArticle> Cevap(string soru) =>
        SearchService.ApplyAnswerRule(BilgiBankasi.AsQueryable(), soru).Take(3).ToList();

    private static Sonuc Siniflandir(string? beklenen, KnowledgeArticle? ilk) =>
        (beklenen, ilk) switch
        {
            (null, null) => Sonuc.DN,
            (null, _) => Sonuc.YP,
            (_, null) => Sonuc.YN,
            _ => ilk.Title == beklenen ? Sonuc.DP : Sonuc.YP
        };

    [Fact]
    public void En_az_10_ornek_soru_var() =>
        Assert.True(Ornekler.Length >= 10);

    [Fact]
    public void Ornek_sorularda_olculen_sonuclar_degismedi()
    {
        var farklar = new List<string>();

        _out.WriteLine($"{"Soru",-38} {"Beklenen",-34} {"İlk sonuç",-34} Sonuç");
        foreach (var (soru, beklenen, olculen) in Ornekler)
        {
            var sonuc = Cevap(soru);
            var ilk = sonuc.FirstOrDefault();
            var sinif = Siniflandir(beklenen, ilk);

            _out.WriteLine($"{soru,-38} {beklenen ?? "-",-34} {ilk?.Title ?? "(cevap yok)",-34} {sinif}" +
                           (sonuc.Count > 1 ? $"  (+{sonuc.Count - 1} ek sonuç)" : ""));

            if (sinif != olculen) farklar.Add($"\"{soru}\": kayıtlı {olculen}, şimdi {sinif}");
        }

        Assert.True(farklar.Count == 0, "Sonucu değişen sorular:\n" + string.Join("\n", farklar));
    }

    [Fact]
    public void Ozet_kayitla_uyumlu()
    {
        // docs/raporlar/chatbot-cevap-kalitesi.md'deki tablo
        var sayilar = Ornekler.GroupBy(o => o.Olculen).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(7, sayilar[Sonuc.DP]);
        Assert.Equal(5, sayilar[Sonuc.DN]);
        Assert.Equal(1, sayilar[Sonuc.YP]);
        Assert.Equal(2, sayilar[Sonuc.YN]);
    }

    // ───── Kayda geçirilen tek tek durumlar ──────────────────────────────

    [Fact]
    public void YN_ek_almis_kelimeler_eslesmiyor()
    {
        // "yazıcıda" ⊄ "yazıcı", "sıkıştı" ⊄ "sıkışması": yalnızca "kağıt" tutuyor (1 < 2)
        Assert.Empty(Cevap("Yazıcıda kağıt sıkıştı"));
        Assert.Equal(Yazici, Cevap("yazıcı kağıt sıkıştı")[0].Title);   // kök haliyle bulunuyor
    }

    [Fact]
    public void YN_tek_ortak_kelime_esigi_gecemiyor()
    {
        // "değiştirilir" hiçbir makalede geçmiyor; "şifre" tek başına yetmiyor
        Assert.Empty(Cevap("şifre nasıl değiştirilir"));
    }

    [Fact]
    public void YP_genel_kelimeler_ilgisiz_makaleyi_getiriyor()
    {
        // "kablo" (gövde) + "bağlantı" (başlık) VPN makalesinde geçiyor
        Assert.Equal(Vpn, Cevap("kablo bağlantı noktası kırıldı")[0].Title);
    }

    [Fact]
    public void Taslak_makale_cevap_olarak_gelmez() =>
        Assert.Empty(Cevap("disk temizliği nasıl yapılır"));

    [Fact]
    public void Tek_kelimelik_soruda_bir_kelime_yeter() =>
        Assert.Equal(Vpn, Cevap("vpn")[0].Title);

    [Fact]
    public void Esik_kelime_sayisina_gore_belirlenir()
    {
        Assert.Equal(1, SearchService.AnswerThreshold(1));
        Assert.Equal(2, SearchService.AnswerThreshold(2));
        Assert.Equal(2, SearchService.AnswerThreshold(6));
    }

    [Fact]
    public void Durak_kelimelerden_olusan_soru_cevapsiz_kalir() =>
        Assert.Empty(Cevap("nasıl yardım lütfen"));
}
