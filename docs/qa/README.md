# QA / bug-bash haftası — Rana Neslihan Kurt

**Hafta:** 30 Kasım – 6 Aralık 2026 · **Kapsam:** tüm site kontrolü, güvenlik, canlıya hazırlık, smoke testleri

## Durum özeti

| Durum | Anlamı |
|---|---|
| ✅ Tamam | Kod / belge / araç teslim edildi |
| 🧪 Çalıştırılacak | Otomatik test veya araç **yazıldı**; senin bilgisayarında `qa-kontrol.bat` / `tarayici_testi.py` ile koşturulup sonucu hata listesine işlenecek. Bu oturumda .NET ve NuGet'e erişim olmadığı için kod burada derlenemedi |
| 👤 Elle | İnsan gerektiriyor (gerçek Safari, sunum provası, ekip toplantısı) |

| # | Görev | Durum | Teslim |
|---|---|---|---|
| 1 | Hata listesi şablonu (Sheets) | ✅ | Sheets: **SDS Hata Listesi** (Hatalar · Test Planı · Tarayıcı Matrisi · Smoke · Özet) · `hata-listesi-sablonu.csv` |
| 2 | Tarayıcı uyumluluğu: Chrome, Safari, Firefox, Edge | ✅ araç · 🧪 · 👤 Safari | `tools/tarayici-testi/` · [tarayici-uyumlulugu.md](tarayici-uyumlulugu.md) |
| 3 | Kırık bağlantı, 404, konsol hatası taraması | ✅ araç · 🧪 | Aynı araç (bütün bağlantılar, 4 tarayıcı × 4 rol) |
| 4 | Güvenlik başlıkları: CSP, X-Content-Type-Options, X-Frame-Options, Referrer-Policy | ✅ | `Services/SecurityHeaders.cs` (+ Permissions-Policy, COOP, Server başlığı kapalı) |
| 5 | OWASP Top 10: IDOR, XSS, CSRF, açık yönlendirme | ✅ **1 yüksek XSS bulundu ve düzeltildi** | [guvenlik-incelemesi.md](guvenlik-incelemesi.md) · `GuvenlikTaramasiTests` |
| 6 | NuGet + jQuery / Bootstrap / jquery-validation taraması | ✅ **CVE-2025-3573 hafifletildi** · 🧪 NuGet komutu | [kutuphane-taramasi.md](kutuphane-taramasi.md) · `qa-kontrol.bat` 4. adım |
| 7 | Tüm sitenin baştan kontrolü (rol × menü / sayfa / form / filtre / sayfalama / CSV / bildirim / hata sayfası) | ✅ plan · 🧪 | Sheets → **Test Planı** (rol × ekran senaryoları) + tarama aracı |
| 8 | Önceliklendirme, dağıtma, regresyon, kapatma | ✅ süreç · 👤 | [bug-bash-sureci.md](bug-bash-sureci.md) |
| 9 | Bildirim kuyruğu: worker, yeniden deneme, yönetici ekranı | ✅ test | `MesajKuyruguSmokeTests` |
| 10 | Onay akışı smoke | ✅ (mevcut testlerle eşleştirildi) · 👤 prova | [smoke-testleri.md §5](smoke-testleri.md#5-onay-akışı) |
| 11 | Eskalasyon smoke | ✅ test | `EskalasyonSmokeTests` (+ `SlaMonitorService.RunOnceAsync`) |
| 12 | Giriş smoke: kilit, 4 gönderim, 5 hatalı kod, zaman aşımı, 8 saat | ✅ test | `GirisVeOturumSmokeTests`, `OtpGonderimSiniriTests`, `MutlakOturumSuresiTests` |
| 13 | Şifre politikası smoke | ✅ test | `SifrePolitikasiSmokeTests` |
| 14 | Eşzamanlı oturum (1) ve ForceLogout | ✅ test | `GirisVeOturumSmokeTests` |
| 15 | macOS / Linux: Docker SQL Server + README | ✅ · 👤 Mac'te doğrulama | `docker-compose.sqlserver.yml`, README → macOS / Linux |
| 16 | Test projesi ↔ uygulama hedef framework | ✅ | **Güncel:** ikisi de `net10.0` (.NET 10 LTS; .NET 8 desteği 10 Kasım 2026'da bittiği için teslimden önce geçildi). `global.json` .NET 10 SDK ister. QA haftasındaki ilk kontrol `net8.0` + `RollForward=Major` üzerindeydi |
| 17 | `appsettings.Production.json`, AllowedHosts, user-secrets / ortam değişkeni | ✅ | `appsettings.Production.json` · `ProductionReadiness` · [canlıya çıkış listesi §4](../kilavuzlar/canliya-cikis-kontrol-listesi.md) |
| 18 | Production'da DevDataSeeder ve DevLogin kapalı: otomatik test | ✅ **1 hata bulundu ve düzeltildi** | `CanliOrtamTests` (Production ortamında gerçek Program.cs) |
| 19 | Production checklist | ✅ | [docs/kilavuzlar/canliya-cikis-kontrol-listesi.md](../kilavuzlar/canliya-cikis-kontrol-listesi.md) |
| 20 | Günlüğü dosyaya yazma + hata sayfası takip no ↔ günlük | ✅ | `Services/FileLogging.cs` · `HataIzlemeKoduTests` |
| 21 | `/health` (DB + migration) | ✅ | `Services/HealthEndpoint.cs` · `HealthUcuTests` |
| 22 | Migration zinciri boş DB'de + `has-pending-model-changes` | ✅ script · 🧪 | `qa-kontrol.bat` 6. adım (asıl DB'ye dokunmaz) |
| 23 | Final demo seed verisini sabitleme | ✅ | `DemoVeriSabitlemeTests` |
| 24 | Katalog: `applyServiceItem` + pasif / silinmiş kalem | ✅ **mesaj iyileştirildi** | `KatalogSmokeTests` · `CatalogRules.ServiceItemError` |
| 25 | Bildirim tercihleri ↔ NotificationDispatcher | ✅ test | `BildirimSmokeTests` |
| 26 | Kritik bildirimler kapatılamıyor mu? | ✅ **kapatılamıyor**, düzeltme gerekmedi | `Kritik_bildirim_tercihle_kapatilamaz_…` |
| 27 | SMTP: Logging ↔ Smtp, test SMTP, retry | ✅ belge · 👤 Mailpit ile 10 dk deneme | [docs/kilavuzlar/smtp-ve-simulasyon.md](../kilavuzlar/smtp-ve-simulasyon.md) |
| 28 | SMS / WhatsApp / e-posta stub'ları "kapsam dışı – simülasyon" | ✅ | README + aynı belge (sunum cümlesi hazır) |
| 29 | DailyDigestService + UnreadCountCache | ✅ test | `BildirimSmokeTests` |

## Bu hafta bulunan ve düzeltilen hatalar

| No | Öncelik | Hata | Düzeltme |
|---|---|---|---|
| BUG-001 | **Yüksek** | Dosya adı üzerinden depolanmış XSS (silme onayı `onclick`) | `data-confirm` + `ui-actions.js` + CSP |
| BUG-002 | Orta | jquery-validation 1.19.5 — CVE-2025-3573 | `validation-tr.js` koruması (dosya güncellemesi önerilir) |
| BUG-003 | Düşük | Canlıda DevLogin belirteçsiz istekte 404 yerine 400 (adres varlığı sızıyor) | `DevelopmentOnly` → yetki filtresi |
| BUG-004 | Orta | CSP / X-Frame-Options / Referrer-Policy yok | `SecurityHeaders` |
| BUG-005 | Düşük | Pasif / silinmiş hizmet kaleminde "Geçerli bir hizmet seçin." (neden belirsiz) | `CatalogRules.ServiceItemError` |
| BUG-006 | Orta | Günlük yalnızca konsolda; takip numarası doğrulanamıyor | `FileLogging` |
| BUG-007 | Orta | Canlı yapılandırma örneği yok; LocalDB ile canlıda açılabiliyor; AllowedHosts "*" | `appsettings.Production.json` + `ProductionReadiness` |
| BUG-008 | Düşük | `Server: Kestrel` başlığı | Kestrel `AddServerHeader = false` |
| BUG-009 | Düşük | Kurulum doğrulama uç noktası yok | `/health` |

Ayrıntılar, adımlar ve kanıtlar Sheets'te ve [guvenlik-incelemesi.md](guvenlik-incelemesi.md)'de.

## Sırada (senin bilgisayarında, ~30 dk)

1. `ServiceDesk\qa-kontrol.bat` → `qa-sonuc-*.txt`. Kırılan test olursa hata listesine yaz (yeni testlerin ilk koşusu).
2. `dotnet run` + `tools\tarayici-testi\python tarayici_testi.py` → `sonuc\hatalar.csv`'yi Sheets'e yapıştır.
3. Perşembe: önceliklendirme ve dağıtma ([bug-bash-sureci.md](bug-bash-sureci.md)).

## Değişen / eklenen dosyalar

**Uygulama:** `Program.cs`, `appsettings.json`, `appsettings.Production.json` (yeni), `Services/SecurityHeaders.cs` (yeni), `Services/HealthEndpoint.cs` (yeni), `Services/FileLogging.cs` (yeni), `Services/ProductionReadiness.cs` (yeni), `Services/CatalogRules.cs`, `Services/SlaMonitorService.cs` (`RunOnceAsync`), `Controllers/PortalController.cs`, `Filters/DevelopmentOnlyAttribute.cs`, `wwwroot/js/ui-actions.js` (yeni), `wwwroot/js/validation-tr.js`, 23 view (nonce, `data-confirm`, `ui-actions.js`)  
**Testler:** `QaOrtak`, `GuvenlikTaramasiTests`, `GirisVeOturumSmokeTests` (+ `OtpGonderimSiniriTests`, `MutlakOturumSuresiTests`), `SifrePolitikasiSmokeTests`, `BildirimSmokeTests` (+ `MesajKuyruguSmokeTests`), `EskalasyonSmokeTests`, `KatalogSmokeTests`, `CanliOrtamTests` (+ `HealthUcuTests`), `HataIzlemeKoduTests`, `QaBirimTests`, `DemoVeriSabitlemeTests`. `ServiceDeskFactory`'de tek satır: testlerde dosya günlüğü kapalı  
**Araç / kurulum:** `ServiceDesk/qa-kontrol.bat|.sh`, `tools/tarayici-testi/`, `docker-compose.sqlserver.yml`, `global.json`  
**Belge:** `README.md`, `docs/qa/*`, `docs/kilavuzlar/canliya-cikis-kontrol-listesi.md`, `docs/kilavuzlar/smtp-ve-simulasyon.md`
