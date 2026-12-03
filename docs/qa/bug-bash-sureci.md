# Bug-bash süreci: bulma → önceliklendirme → dağıtma → regresyon → kapatma

Hata listesi: **Sheets → "SDS Hata Listesi"** (Google Sheets'e de aktarılabilir, aynı sütunlar `docs/qa/hata-listesi-sablonu.csv`'de).

## 1. Bulma (Çarşamba–Perşembe)

| Kaynak | Kim | Çıktı |
|---|---|---|
| `qa-kontrol.bat` (derleme, bütün testler — 1261, paket taraması, migration) | Rana | Kırılan test → satır, Kaynak = "QA testi" |
| `tarayici_testi.py` (4 tarayıcı × 4 rol, bütün bağlantılar) | Rana | `hatalar.csv` → Sheets'e yapıştır, Kaynak = "Tarayıcı taraması" |
| Elle keşif: "Test Planı" sekmesindeki rol × ekran senaryoları | Herkes kendi rolüne | Satır + ekran görüntüsü |
| Gerçek Safari / iPhone | Mac'i olan üye | Satır, Tarayıcı = Safari |

**İyi bir hata kaydı:** tek hata, tek satır. Adımlar numaralı ve tekrar üretilebilir; beklenen ve gerçekleşen ayrı yazılır; ekran görüntüsü veya `sonuc/ekran/...png` yolu eklenir.

## 2. Önceliklendirme (Perşembe akşamı, 15 dk)

| Öncelik | Tanım | Örnek | Hedef süre |
|---|---|---|---|
| **Kritik** | Güvenlik açığı, veri kaybı, demo akışını durduran hata | XSS, başkasının talebini görme, giriş yapılamıyor | Aynı gün |
| **Yüksek** | Ana akış çalışıyor ama yanlış sonuç veriyor, 500 hatası | SLA yanlış hesaplanıyor, CSV boş iniyor | Cuma |
| **Orta** | Yan akış hatası, tek tarayıcıya özgü bozulma, 404 bağlantı | Firefox'ta tarih seçici, kırık menü linki | Pazartesi |
| **Düşük** | Görsel / metin, iyileştirme | Hizalama, yazım hatası | Demo sonrası |

## 3. Dağıtma

Her satırın **Sorumlu** sütunu, hatanın bulunduğu alanın sahibine yazılır. Sahiplik Task Manager'daki görev dağılımına göre belirlenir. Sorumlu, "Durum"u **Atandı → Düzeltiliyor** yapar. Düzeltmeyi yapan, commit / PR mesajına hata numarasını yazar (ör. `BUG-014: Firefox tarih seçici`).

## 4. Regresyon (tekrar test)

Düzeltme gelince **bulan kişi** (yoksa Rana):
1. Satırdaki adımları tekrar uygular.
2. `qa-kontrol.bat` çalıştırır. Hiçbir test kırılmamalı, düzeltme başka bir yeri bozmamalı.
3. Hata otomatik teste dönüştürülebiliyorsa test yazılır. Bu haftaki XSS, DevLogin ve katalog düzeltmeleri böyle yapıldı.
4. Durum: **Doğrulandı**. Tekrar üretilirse **Yeniden açıldı** olur ve not düşülür.

## 5. Kapatma

Bütün **Kritik** ve **Yüksek** satırlar "Doğrulandı" olunca:
- Son bir `qa-kontrol.bat` + `tarayici_testi.py` turu atılır. Sonuç dosyaları `docs/qa/sonuclar/` altına tarihle konur.
- Satırlar **Kapandı** yapılır. Orta / Düşük olanlar ya kapanır ya da "Ertelendi" ile bir sonraki sprinte taşınır (gerekçe yazılır).
- Sheets'teki **Özet** sekmesi (öncelik × durum sayıları) sunuma eklenir.

## Durum değerleri

`Yeni` → `Atandı` → `Düzeltiliyor` → `Test bekliyor` → `Doğrulandı` → `Kapandı`  
Yan durumlar: `Yeniden açıldı`, `Ertelendi`, `Hata değil`, `Tekrar`
