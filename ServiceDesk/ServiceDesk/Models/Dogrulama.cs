namespace ServiceDesk.Models;

// FORM DOĞRULAMA METİNLERİ (SDS-302)
//
// Aynı kuralın metni daha önce her model dosyasında yeniden yazılıyordu:
// "Ad girin" / "Adınızı girin", "E-posta girin" / "E-posta adresinizi girin",
// bazısı noktayla bitiyor bazısı bitmiyordu. Kullanıcı aynı hatayı iki
// ekranda iki farklı cümleyle görüyordu.
//
// Metinler artık tek yerde. Yaklaşım Ui.cs'teki etiket yaklaşımının aynısı:
// arayüze çıkan her Türkçe metin bir sabitten gelir.
//
// YAZIM KURALLARI (hepsi bu dosyada uygulanır):
//   • EMİR kipi ve NE YAPILACAĞI: "Geçersiz değer" değil,
//     "E-posta adresi ad@alan.com biçiminde olmalı."
//   • Cümle noktayla biter.
//   • Biçim kuralı varsa ÖRNEK verilir.
//   • Sayı taşıyan kurallar (en fazla N karakter) burada DEĞİL: onların
//     metni TurkishValidation'daki varsayılandan gelir ve {1} ile
//     attribute'un kendi sınırını yazar — sayı iki yerde tutulmaz.
//
// İstemci / sunucu tutarlılığı: bu metinler DataAnnotations üzerinde
// durduğu için jQuery unobtrusive data-val-* özniteliklerine aynen
// kopyalanır; tarayıcıdaki uyarı ile sunucunun döndürdüğü uyarı aynıdır.
public static class Dogrulama
{
    // ───── Kimlik bilgileri ──────────────────────────────────────────────
    public const string Ad = "Ad girin.";
    public const string Soyad = "Soyad girin.";

    public const string Eposta = "E-posta adresi girin.";
    public const string EpostaBicimi = "E-posta adresi ad@alan.com biçiminde olmalı.";

    public const string Telefon = "Telefon numarası girin.";
    public const string TelefonBicimi = "Telefon numarası 0532 123 45 67 biçiminde olmalı.";

    // ───── Şifre ─────────────────────────────────────────────────────────
    public const string Sifre = "Şifrenizi girin.";
    public const string MevcutSifre = "Mevcut şifrenizi girin.";
    public const string YeniSifre = "Yeni şifrenizi girin.";
    public const string SifreTekrari = "Yeni şifreyi bir kez daha girin.";
    public const string SifrelerAyniOlmali = "İki şifre aynı olmalı.";

    // ───── İki adımlı doğrulama ──────────────────────────────────────────
    public const string Kanal = "Kodun gönderileceği kanalı seçin.";
    public const string Kod = "Size gönderilen 6 haneli kodu girin.";
    public const string KodBicimi = "Kod 6 rakamdan oluşmalı (ör. 123456).";

    // ───── Serbest metin ─────────────────────────────────────────────────
    public const string Mesaj = "Mesaj yazın.";
}
