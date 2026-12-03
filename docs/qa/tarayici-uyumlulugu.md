# Tarayıcı uyumluluğu ve tüm site taraması

## Otomatik tarama: `tools/tarayici-testi/tarayici_testi.py`

Bir script, dört tarayıcıda ve üç rolde (artı giriş yapmamış ziyaretçi) sitedeki **bütün bağlantıları** gezer ve şunları raporlar:

| Kontrol | Nasıl |
|---|---|
| 404 / 500 sayfalar | Her sayfanın HTTP durum kodu |
| Kırık bağlantılar | Sayfadaki her `<a href>` ayrıca istenir; 4xx / 5xx dönenler yazılır |
| Yüklenemeyen dosyalar | CSS / JS / görsel / yazı tipi isteklerinden 4xx dönen ya da başarısız olanlar |
| JavaScript konsol hataları | `console.error`, yakalanmamış istisnalar (`pageerror`) |
| CSP ihlalleri | `securitypolicyviolation` olayları. Yeni güvenlik başlığının bir şeyi bozup bozmadığını gösterir |
| Yetki | Rolün açmaması gereken sayfa açılıyor mu? (ör. Kullanıcı → `/Users`) |
| CSV indirme | `…Csv` uçları istenir; durum kodu ve içerik türü kontrol edilir |
| Ekran görüntüsü | Her sayfa × tarayıcı × rol, tam sayfa |

Çıktılar (`sonuc/` klasörü):
- `rapor.html`: özet, bulgular ve ekran görüntüsü galerisi
- `hatalar.csv`: **hata listesi şablonuyla aynı sütunlar**; Sheets'e doğrudan yapıştırılır
- `sayfalar.csv`: gezilen her sayfa, durum kodu ve yüklenme süresi

Script yalnızca GET ile gezinir, form göndermez. Çıkış, bildirim açma gibi durum değiştiren adresleri atlar.

### Kurulum ve çalıştırma (Windows)

```bat
pip install playwright
python -m playwright install chromium firefox webkit

rem 1. pencere: uygulama (Development ortamı, DevLogin düğmeleri için)
cd ServiceDesk\ServiceDesk
dotnet run

rem 2. pencere: tarama (~10-15 dk, 4 tarayıcı x 4 rol)
cd tools\tarayici-testi
python tarayici_testi.py
rem telefon ekranı için ayrıca:
python tarayici_testi.py --mobil --cikti sonuc-mobil --tarayici chromium webkit
```

Edge, `msedge` kanalıyla bilgisayardaki Edge'i kullanır (Windows'ta kurulu gelir).

### Safari hakkında

Windows'ta gerçek Safari yoktur. Script'teki `webkit`, Safari'nin **motorudur** (aynı render ve JavaScript motoru) ve hataların büyük çoğunluğunu yakalar. Kesin sonuç için **Mac'i olan ekip üyesi**:
1. Aynı script'i `--tarayici webkit` ile çalıştırır.
2. Aşağıdaki elle kontrol listesini gerçek Safari'de bir kez yapar.

## Uyumluluk matrisi

Test sonuçları **Sheets → "Tarayıcı Matrisi"** sekmesinde doldurulur. Satırlar:

| Ekran | Chrome | Firefox | Safari | Edge | Telefon (Chrome / Safari) |
|---|---|---|---|---|---|
| Giriş: e-posta + şifre, göz simgesi, Caps Lock uyarısı | | | | | |
| OTP: 6 kutu, yapıştırma, SMS'ten otomatik doldurma, geri sayım | | | | | |
| Portal: talep listesi, popup detay, yeni talep + sürükle-bırak ek | | | | | |
| Portal: hizmet seçince otomatik dolum (`applyServiceItem`) | | | | | |
| Yönetim: Dashboard grafikleri (Chart.js) | | | | | |
| Yönetim: talep listesi filtre / sayfalama / CSV indirme | | | | | |
| Yönetim: talep detayı (yorum, ek, eskalasyon, birleştirme) | | | | | |
| Onaylar, vekalet tarih seçici | | | | | |
| Bildirim zili (sayaç yoklaması) | | | | | |
| Oturum zaman aşımı penceresi | | | | | |
| Koyu / açık tema geçişi | | | | | |
| TR / EN dil geçişi | | | | | |
| Chatbot penceresi | | | | | |
| Yazdır (talep detayı, yönetim gözden geçirme) | | | | | |
| Hata sayfaları (404 / 403) | | | | | |

### Safari / WebKit'te özellikle bakılacaklar

- `<input type="date">` / `datetime-local` (vekalet, plan penceresi): Safari'nin tarih seçicisi farklı görünür; değer `yyyy-MM-dd` gelmeli.
- `autocomplete="one-time-code"` (OTP): iPhone'da SMS'ten kod önerisi klavyenin üstünde çıkmalı.
- `backdrop-filter` (üst bar bulanıklığı): eski Safari sürümleri `-webkit-` önekini ister.
- Dosya sürükle-bırak ve `Ctrl+V` / `⌘+V` ile ekran görüntüsü yapıştırma.
- Oturum çerezi: Safari'nin "siteler arası izlemeyi engelle" ayarı `SameSite=Lax` çerezi engellememeli.
