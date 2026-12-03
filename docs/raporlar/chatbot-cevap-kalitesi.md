# Chatbot cevap kalitesi testi (SDS-258)

**Test:** `ServiceDesk.Tests/ChatbotAnswerQualityTests.cs`
**Ölçülen kural:** `SearchService.ApplyAnswerRule` — soru kelimelere bölünür (3+ harf, durak kelimeler atılır); tek kelimelik soruda **1**, diğerlerinde **en az 2** kelimenin makalenin başlık / gövde / kategorisinde geçmesi gerekir. Yalnızca yayındaki makaleler aranır.

**Bilgi bankası:** geliştirme verisindeki 4 makale (`DevDataSeeder`) + "Outlook'ta e-posta gönderilemiyor" + taslak durumda "Disk temizliği".

## Sonuçlar

| # | Soru | Beklenen makale | İlk sonuç | Sonuç |
|---|---|---|---|---|
| 1 | VPN bağlantım sürekli kopuyor | VPN bağlantı sorunları | VPN bağlantı sorunları | DP |
| 2 | vpn | VPN bağlantı sorunları | VPN bağlantı sorunları | DP |
| 3 | kağıt sıkışması nasıl giderilir | Yazıcı kağıt sıkışması giderme | Yazıcı kağıt sıkışması giderme | DP |
| 4 | şifremi unuttum | Şifre sıfırlama adımları | Şifre sıfırlama adımları | DP |
| 5 | yeni şifre oluşturma | Şifre sıfırlama adımları | Şifre sıfırlama adımları (+1 ek sonuç) | DP |
| 6 | değişiklik talebi açmak istiyorum | Değişiklik talebi nasıl açılır | Değişiklik talebi nasıl açılır | DP |
| 7 | outlook e-posta gönderemiyorum | Outlook'ta e-posta gönderilemiyor | Outlook'ta e-posta gönderilemiyor | DP |
| 8 | Yazıcıda kağıt sıkıştı | Yazıcı kağıt sıkışması giderme | (cevap yok) | **YN** |
| 9 | şifre nasıl değiştirilir | Şifre sıfırlama adımları | (cevap yok) | **YN** |
| 10 | kablo bağlantı noktası kırıldı | — | VPN bağlantı sorunları | **YP** |
| 11 | internet çok yavaş | — | (cevap yok) | DN |
| 12 | ekran kartı bozuldu | — | (cevap yok) | DN |
| 13 | toplantı odası rezervasyonu | — | (cevap yok) | DN |
| 14 | disk temizliği nasıl yapılır | — (makale taslak) | (cevap yok) | DN |
| 15 | talep durumu nedir | — | (cevap yok) | DN |

DP: doğru pozitif · DN: doğru negatif · YP: yanlış pozitif · YN: yanlış negatif

## Özet

| | Sayı |
|---|---|
| Doğru pozitif | 7 |
| Doğru negatif | 5 |
| Yanlış pozitif | 1 |
| Yanlış negatif | 2 |
| **Doğruluk** | 12 / 15 (%80) |
| Kesinlik (precision) | 7 / 8 (%87,5) |
| Duyarlılık (recall) | 7 / 9 (%77,8) |

## Kayda geçen hatalar

**YN-1 — "Yazıcıda kağıt sıkıştı"**
Arama kelimenin makalede *olduğu gibi* geçmesine bakar. "yazıcıda" ve "sıkıştı" ek aldığı için "yazıcı" ve "sıkışması" ile eşleşmez; yalnızca "kağıt" tutar (1 < 2). Aynı soru kök haliyle ("yazıcı kağıt sıkıştı") doğru makaleyi bulur.

**YN-2 — "şifre nasıl değiştirilir"**
"nasıl" durak kelime; kalan iki kelimeden yalnızca "şifre" makalede geçiyor. Eşik 2 olduğu için cevap verilmiyor; soru "Cevapsız sorular" listesine düşüyor.

**YP-1 — "kablo bağlantı noktası kırıldı"**
"kablo" VPN makalesinin gövdesinde ("doğrudan kablo ile deneyin"), "bağlantı" başlığında geçtiği için iki kelime eşiği aşılıyor ve donanım arızası sorusuna VPN makalesi öneriliyor.

**Ek sonuç (soru 5):** "yeni şifre oluşturma" sorusunda Outlook makalesi de ikinci sırada geliyor ("yeniden" ⊃ "yeni", "şifrenizi" ⊃ "şifre"). İlk sonuç doğru olduğu için DP sayıldı.

## Değerlendirme

- Eşik 2, yanlış pozitifleri düşük tutuyor (15 soruda 1). Eşik 1'e indirilirse YN-2 düzelir ama "internet çok yavaş", "ekran kartı bozuldu" gibi tek ortak kelimeli sorular da ilgisiz makale alır.
- Yanlış negatiflerin kaynağı Türkçe ekler. Kök bulma (stemming) ya da SQL Server full-text araması bu sorunu azaltır; şu an LocalDB'de full-text kurulu olmadığı için (bkz. `SearchRanking.cs`) uygulanmadı.
- Yapay zekâ modu bu kararı değiştirmez: model, yalnızca bu kuralın bulduğu makaleleri bağlam olarak alır. YP-1 gibi durumlarda sistem prompt'u modelin ilgisiz makaleyi kullanmayıp "bilgi bulamadım" demesini ister.
- Eşik ya da skor kuralı değişirse test hangi sorunun sonucunun değiştiğini adıyla raporlar; bu tablo ve testteki beklentiler birlikte güncellenmelidir.
