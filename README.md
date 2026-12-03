# ServiceDesk – ISO 9001 IT Servis Masası (SDS-07)

**Dil:** Türkçe · [English](README.en.md)

## Proje Bilgileri

**Üniversite:** İstanbul Kültür Üniversitesi  
**Ders:** SEN0421 - Software Development with Standards  
**Dönem:** 2026-2027 Güz Dönemi  
**Proje Konusu:** IT Service Desk / Servis Masası (ISO 9001 odaklı)  
**Teknoloji:** .NET 10 (LTS) · ASP.NET Core 10 MVC + Entity Framework Core (Code First) + SQL Server LocalDB + Bootstrap 5  
**Proje Durumu:** Final / teslime hazır (Sprint 1–4 tamamlandı)  
**Task Manager:** [SEN0421 Project Management & Effort Tracker](https://docs.google.com/spreadsheets/d/12s66pasKcXvweL7JilKvezp6jXVdAZZhSq2FmvtDq34/edit?gid=0#gid=0) (Business Analyst — Google Sheets)

---

## Proje Durumu

Sprint 1–4 tamamlandı; uygulama **teslime hazır** final sürümündedir. UAT 96/96 geçti; macOS üzerinde elle de koşuldu ([24 senaryo, 5 bulgu düzeltildi](docs/test/uat-manuel-kosu-macos.md)). QA paketi ve teslim belgeleri `docs/` altındadır.

### Hazır olanlar
- Giriş: e-posta + şifre → OTP kanal seçimi → 6 haneli kod; rol bazlı yönlendirme (`Admin`/`Agent` → Dashboard, `User` → Portal)
- Kullanıcı portalı: talep açma, dosya / ekran görüntüsü yükleme, takip, memnuniyet anketi
- Yönetim paneli: talep listesi (filtre + sayfalama), atama, durum, arşiv, onaylar, KPI dashboard
- **SLA yönetim UI:** politikalar `/SlaPolicies`, mesai takvimleri `/SlaCalendars` (tatil günleri)
- SLA hesaplama + arka plan izleme (`SlaMonitorService`): uyarı, ihlal, eskalasyon (yeniden atama + bildirim)
- **Toplu atama** (`BulkAssign`) ve destek **iş yükü sıralaması** (`AgentWorkloadRanking`)
- Değişiklik yönetimi: ChangeDetail, çok adımlı onay (yüksek risk)
- ISO kalite katmanı: uygunsuzluklar, bilgi bankası, memnuniyet anketleri, yönetim gözden geçirme (md. 9.3)
- Katalog (kategori / birim / ekip), eskalasyon kuralları, kullanıcı yönetimi
- Soft-delete arşiv; **Uploads Retention** + OrphanScan; şifre karmaşıklığı; dosya imza doğrulama; eşzamanlı düzenleme
- **KVKK** kullanıcı anonimleştirme; denetim kaydı (`/Audit`)
- Raporlar + **CSV dışa aktarım:** birim SLA uyumu, eskalasyon, uygunsuzluk, personel efor, makale kullanımı, yönetim gözden geçirme
- Yapay zekâ destek asistanı (chatbot): `ChatbotController` + RAG, talep taslağı, cevapsız soru akışı
- **Arayüz dili: Türkçe / İngilizce** — üst bardaki **TR / EN** düğmesi bütün ekranları değiştirir; seçim tarayıcıda hatırlanır
- Açık / koyu tema (metinlerde WCAG kontrastı ≥ 4.5:1)
- Birim + entegrasyon testleri (`ServiceDesk.Tests`, WebApplicationFactory), QA kontrol betiği, kapsam raporu

### Bilinen kısıtlar (kapsam dışı)

> **Simülasyon:** SMS, WhatsApp ve antivirüs taraması gerçek sağlayıcıya bağlı değildir; mesaj / tarama uygulama günlüğüne yazılır, Development'ta OTP kodu ekranda "Demo kod" olarak görünür. Arayüzler gerçek sağlayıcıya hazırdır. **E-posta gerçek SMTP ile gönderebilir** (`Messaging:Email:Mode = Smtp`). Ayrıntı: [docs/kilavuzlar/smtp-ve-simulasyon.md](docs/kilavuzlar/smtp-ve-simulasyon.md)

- **SSO / Active Directory yok** — kimlik doğrulama yerel hesap + OTP
- **Gerçek SMS / WhatsApp yok** — yalnızca simülasyon (Development demo kod / log)
- **CMDB / varlık envanteri yok**
- **Antivirüs stub** — `Uploads:Scanner:Provider = Logging` (gerçek ClamAV/Defender bağlı değil)
- **Chatbot üretim LLM** — varsayılan `Logging` sağlayıcısı; gerçek model için `Chatbot:ApiKey` (user-secrets / ortam değişkeni) gerekir
- SMTP canlıda yapılandırılmalıdır; varsayılan geliştirme modu log’a yazar
- **İngilizce arayüz** tarayıcıda sözlükle (`wwwroot/i18n/en.json`) uygulanır; e-posta, SMS metinleri ve CSV dışa aktarımları Türkçe kalır, kullanıcının girdiği içerik (talep başlıkları, yorumlar, makaleler) çevrilmez

---

## Ekip Üyeleri

| Öğrenci No | Ad Soyad |
|------------|----------|
| 2100005226 | Emirhan Mollahüseyinoğlu |
| 2200005590 | Onur Akyüz |
| 2300006496 | Rana Neslihan Kurt |
| 2300007578 | Zeynep Avcı |

---

## Proje Açıklaması

ServiceDesk, ISO 9001 süreçlerine uygun bir IT servis masası uygulamasıdır. Kullanıcılar arıza (incident) ve değişiklik (change) talepleri açabilir; sistem önceliğe göre SLA sürelerini hesaplar, ihlalleri izler, eskalasyon uygular ve yöneticilere KPI odaklı bir panel sunar.

### Temel özellikler
- **Talepler:** Incident / Change, öncelik, durum, yorum, ek dosya, soft-delete arşiv
- **SLA:** Kritik 4s · Yüksek 8s · Orta 24s · Düşük 72s (seed politikası)
- **Eskalasyon:** SLA aşımında hedef role yeniden atama + bildirim
- **Dashboard:** Açık talepler, SLA ihlali, uyum oranı, MTTR, CSAT
- **Bildirimler:** SLA, onay, atama, eskalasyon (uygulama içi; e-posta stub)
- **Anket:** Çözülen talepler için memnuniyet değerlendirmesi
- **Yetki:** `AuthorizeRole` — User → Portal; Agent/Admin → yönetim

---

## Ekran görüntüleri

| | |
|---|---|
| ![Destek paneli genel bakış](docs/screenshots/04-dashboard.jpg) | ![Talep detayı](docs/screenshots/06-talep-detay.jpg) |
| Destek paneli: KPI, SLA, CSAT | Talep detayı: eskalasyon, atama, öncelik |
| ![Kullanıcı portalı](docs/screenshots/03-portal-taleplerim.jpg) | ![Yönetim gözden geçirme](docs/screenshots/18-yonetim-gozden-gecirme.jpg) |
| Kullanıcı portalı | Yönetim gözden geçirme (ISO 9001 md. 9.3) |

Tüm ekranlar (19): [docs/screenshots/README.md](docs/screenshots/README.md)

---

## Kurulum

Proje klasörü: `ServiceDesk/ServiceDesk`

### Tek tık (Windows)
`kurulum.bat` dosyasına çift tıkla, ardından:

```bash
dotnet run
```

### Tek tık (macOS / Linux)
```bash
cd ServiceDesk/ServiceDesk
chmod +x kurulum.sh
./kurulum.sh
dotnet run
```

> `kurulum.sh`, `kurulum.bat`ın karşılığıdır: paketleri indirir, `dotnet-ef` 10.0.14'ü hazırlar, bekleyen model değişikliği varsa migration üretir, veritabanını günceller. LocalDB yalnızca Windows'ta çalıştığı için macOS / Linux'ta bağlantı dizesi değiştirilmelidir; iki seçenek (Docker içinde SQL Server ya da SQLite) `kurulum.sh` dosyasının başındaki açıklamada adım adım yazılıdır. Betik Windows'a özgü LocalDB adımını sessizce atlamaz: platformu bildirir ve bağlantı dizesi tanımlı değilse uyarır.

### macOS / Linux: SQL Server'ı Docker'da çalıştırma

LocalDB yalnızca Windows'ta vardır. macOS ve Linux'ta aynı motor (SQL Server 2022) Docker'da çalıştırılır. **Kod değişikliği gerekmez**, yalnızca bağlantı dizesi değişir.

1. [Docker Desktop](https://www.docker.com/products/docker-desktop/) kurun. **Apple Silicon (M1/M2/M3):** Settings → General → *Use Rosetta for x86_64/amd64 emulation* açık olmalı.
2. Depo kök klasöründe SQL Server'ı başlatın:
   ```bash
   docker compose -f docker-compose.sqlserver.yml up -d
   docker compose -f docker-compose.sqlserver.yml ps      # STATUS: healthy olana kadar bekleyin (~30 sn)
   ```
3. Bağlantı dizesini **bu terminal oturumu için** verin (dosyaya yazılmaz):
   ```bash
   export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=ServiceDeskDb;User Id=sa;Password=Guclu_Sifre1;TrustServerCertificate=True"
   ```
   Kalıcı yapmak isterseniz: `dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<aynı değer>"` (proje klasöründe).
4. Kurulum ve çalıştırma:
   ```bash
   cd ServiceDesk/ServiceDesk
   chmod +x kurulum.sh && ./kurulum.sh
   dotnet run
   ```
5. **Kurulumu doğrulayın:** tarayıcıda `http://localhost:5220/health` → `"status": "Healthy"`, `"databaseConnected": true`, `"pending": 0`.

| Platform | Doğrulandı | Not |
|---|---|---|
| Windows 11 + LocalDB | `kurulum.bat` + `/health` | Varsayılan yol |
| macOS / Linux + Docker SQL Server 2022 | `kurulum.sh` + `/health` | **Doğrulandı** (3 Aralık 2026, macOS Apple Silicon, .NET 10): `Healthy`, 37 migration, bekleyen yok · [manuel UAT koşusu](docs/test/uat-manuel-kosu-macos.md) |

Durdurmak: `docker compose -f docker-compose.sqlserver.yml down` (verilerle birlikte silmek için sonuna `-v`).

### Kurulum doğrulama: `/health`

Uygulama çalışırken `GET /health` giriş istemeden durumu JSON olarak döner:

| `status` | HTTP | Anlamı | Ne yapılır |
|---|---|---|---|
| `Healthy` | 200 | Veritabanına bağlı, bekleyen migration yok | — |
| `Degraded` | 200 | Bağlı ama uygulanmamış migration var (`migrations.pendingNames`) | `dotnet ef database update` |
| `Unhealthy` | 503 | Veritabanına bağlanılamıyor | Bağlantı dizesi / SQL Server / LocalDB (`sqllocaldb start MSSQLLocalDB`) |

Bağlantı dizesi, sunucu adı veya hata ayrıntısı yanıtta **yer almaz**; ayrıntı `Logs/servicedesk-YYYYMMDD.log` dosyasındadır.

### Elle
```bash
cd ServiceDesk/ServiceDesk
dotnet restore
dotnet tool restore
dotnet ef database update
dotnet run
```

> Gerekli: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Proje `net10.0` hedefler (.NET 8'in desteği 10 Kasım 2026'da sona erdi).

### Demo veritabanını sıfırlama

Demoyu ya da bir test senaryosunu temiz veriyle baştan koşmak için kullanılır: veritabanı silinir, migration'lar baştan uygulanır ve örnek veri yeniden üretilir.

```bash
cd ServiceDesk/ServiceDesk
demo-sifirla.bat            # Windows
./demo-sifirla.sh           # macOS / Linux (önce: chmod +x demo-sifirla.sh)
```

> ⚠️ **Veritabanındaki bütün veri kalıcı olarak silinir** (talepler, kullanıcılar, ekler, denetim kayıtları). Geri alınamaz. Script çalışmadan önce onay sorar; onay vermezsen veritabanına dokunmaz.

**Yük denemesi için 1000+ talep** (SDS-354 performans ölçümü) — hedeflenen talep sayısı parametre olarak verilir:

```bash
demo-sifirla.bat 1000       # Windows
./demo-sifirla.sh 1000      # macOS / Linux
```

Aynı ayar script olmadan da verilebilir: `appsettings.Development.json` → `DevData:SeedTicketCount` ya da ortam değişkeni `DevData__SeedTicketCount`. Değer `0` (varsayılan) ise bugünkü hacim üretilir: 18 talep. Örnek veri `Random` tohumu sabit olduğu için aynı sayıda talep her sıfırlamada aynı veriyi üretir.

| Hedef | Talep | SLA ihlali | Anket | Uygunsuzluk | Açılış tarihi aralığı | Süre |
|---|---|---|---|---|---|---|
| varsayılan (`0`) | 18 | 4 | 8 | 6 | son 30 gün | ~3 sn |
| `1000` | 1000 | 156 | 366 | 209 | son 125 gün | ~28 sn |

> Yalnızca örnek veri üretmek (veritabanını silmeden) için: `dotnet run -- --seed`. Bu anahtar web sunucusunu başlatmaz, veriyi üretip çıkar ve yalnızca Development ortamında çalışır.

### Testler
```bash
cd ServiceDesk
dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj
```

- **Birim testleri:** saf kural sınıfları, chatbot (sahte LLM istemcisiyle), arka plan servislerinin zaman kuralları
- **Entegrasyon testleri** (`ServiceDesk.Tests/Integration`): uygulama `WebApplicationFactory` ile bellekte ayağa kalkar, veritabanı bellekte SQLite'tır (SQL Server gerekmez). Giriş + OTP akışı, yetki matrisi, talep yaşam döngüsü, chatbot akışı
- **Güvenlik denetimi:** tüm POST uçlarının antiforgery ya da JSON gövde kuralıyla korunduğu otomatik kontrol edilir
- **Kapsam raporu:** `ServiceDesk/kapsam-raporu.bat` → `ServiceDesk/TestResults/KapsamRaporu/index.html`
- **Chatbot cevap kalitesi (SDS-258):** [`docs/raporlar/chatbot-cevap-kalitesi.md`](docs/raporlar/chatbot-cevap-kalitesi.md)
- **Kullanıcı kabul testi (SDS-356):** [`docs/test/uat-kabul-testi.md`](docs/test/uat-kabul-testi.md) — rol bazlı kabul senaryoları ve sonuç tablosu
- **Yönetim gözden geçirme demo senaryosu (SDS-265):** [`docs/sunum/yonetim-gozden-gecirme-demo.md`](docs/sunum/yonetim-gozden-gecirme-demo.md) — md. 9.3 paketinin sunum akışı ve ekran ↔ CSV eşleşmesi
- **Performans ve indeksler (SDS-354 / SDS-355):** [`docs/raporlar/performans-raporu.md`](docs/raporlar/performans-raporu.md) — 1000 taleplik ölçüm, sorgu sayıları, indeks kararları

### Sprint 4 teslim belgeleri

| Belge | İçerik |
|---|---|
| [docs/kilavuzlar/uploads-saklama-politikasi.md](docs/kilavuzlar/uploads-saklama-politikasi.md) | Uploads Retention / OrphanScan yapılandırması |
| [docs/sunum/e2e-sunum-checklist.md](docs/sunum/e2e-sunum-checklist.md) | Manuel E2E sunum kontrol listesi |
| [docs/kilavuzlar/kullanici-kilavuzu.md](docs/kilavuzlar/kullanici-kilavuzu.md) | Portal / Destek / Yönetici — ne nerede |
| [docs/sunum/sunum-senaryosu.md](docs/sunum/sunum-senaryosu.md) | 8–10 dk demo senaryosu (sabit ekran sırası) |
| [docs/raporlar/surum-notlari-sprint1-4.md](docs/raporlar/surum-notlari-sprint1-4.md) | Sprint 1–4 sürüm notları |
| [docs/standartlar/rtm-final.md](docs/standartlar/rtm-final.md) | Gereksinim izlenebilirlik matrisi (FR/NFR) |
| [docs/standartlar/ieee-1016-tasarim.md](docs/standartlar/ieee-1016-tasarim.md) | IEEE 1016 tarzı yazılım tasarım belgesi |
| [docs/standartlar/ieee-1012-vv-raporu.md](docs/standartlar/ieee-1012-vv-raporu.md) | IEEE 1012 tarzı V&V / test raporu |
| [docs/raporlar/sprint4-ilerleme-ve-final-rapor.md](docs/raporlar/sprint4-ilerleme-ve-final-rapor.md) | Sprint 4 ilerleme + final proje raporu |
| [docs/sunum/sunum-slaytlari.md](docs/sunum/sunum-slaytlari.md) | Sunum slayt taslağı |
| [docs/raporlar/retrospektif-lessons-learned.md](docs/raporlar/retrospektif-lessons-learned.md) | Retrospektif ve lessons learned |

### Kalite güvencesi (QA) — tek komut

Windows:

```bat
cd ServiceDesk
qa-kontrol.bat
```

macOS / Linux: `cd ServiceDesk && ./qa-kontrol.sh`

Derleme → bütün testler → NuGet güvenlik açığı taraması → eski paketler → **migration zincirinin boş veritabanında baştan çalıştırılması + model/migration farkı** → `/health`. Hepsi tek bir `qa-sonuc-TARIH.txt` dosyasına yazılır.

| Belge | İçerik |
|---|---|
| [docs/qa/README.md](docs/qa/README.md) | QA haftası özeti, araçlar, dosya haritası |
| [docs/qa/guvenlik-incelemesi.md](docs/qa/guvenlik-incelemesi.md) | OWASP Top 10: IDOR, XSS, CSRF, açık yönlendirme; bulunan ve düzeltilen açıklar |
| [docs/qa/kutuphane-taramasi.md](docs/qa/kutuphane-taramasi.md) | jQuery / Bootstrap / jquery-validation / NuGet sürüm ve CVE taraması |
| [docs/qa/smoke-testleri.md](docs/qa/smoke-testleri.md) | Giriş, şifre, oturum, kuyruk, onay, eskalasyon, katalog, bildirim smoke'ları ↔ testler |
| [docs/qa/tarayici-uyumlulugu.md](docs/qa/tarayici-uyumlulugu.md) | Chrome / Firefox / Safari (WebKit) / Edge taraması: kırık link, 404, konsol hatası, CSP |
| [docs/qa/bug-bash-sureci.md](docs/qa/bug-bash-sureci.md) | Önceliklendirme, dağıtma, regresyon, kapatma |
| [docs/kilavuzlar/canliya-cikis-kontrol-listesi.md](docs/kilavuzlar/canliya-cikis-kontrol-listesi.md) | DevLogin / seed kapalı, HTTPS / HSTS, gizli bilgi, yedekleme |
| [docs/kilavuzlar/smtp-ve-simulasyon.md](docs/kilavuzlar/smtp-ve-simulasyon.md) | SMTP Logging ↔ Smtp, test SMTP sunucusu, simülasyon kapsamı |

**Güvenlik başlıkları:** Her yanıtta `Content-Security-Policy` (istek başına nonce), `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `Permissions-Policy` gönderilir (`Services/SecurityHeaders.cs`). Satır içi `onclick` / `onsubmit` **kullanılmaz**; onay pencereleri `data-confirm="…"` ile yazılır (`wwwroot/js/ui-actions.js`). Yeni bir satır içi `<script>` gerekiyorsa `nonce="@Context.CspNonce()"` eklenmelidir.

**Günlük dosyası:** `ServiceDesk/ServiceDesk/Logs/servicedesk-YYYYMMDD.log`. Hata ekranındaki "Takip numarası" bu dosyada aranınca hatanın tam kaydı bulunur.

### Demo hesaplar (yalnızca Development)
| E-posta | Şifre | Rol |
|---|---|---|
| `admin@servicedesk.local` | `admin123` | Yönetici |
| `agent@servicedesk.local` | `agent123` | Destek |
| `user@servicedesk.local` | `user123` | Kullanıcı |

Development’ta giriş sayfasında şifresiz **DevLogin** ve OTP demo kodu yalnızca bu bilgisayardan görünür. Yeni belirlenen şifrelerde karmaşıklık kuralı zorunludur (büyük/küçük harf, rakam, özel karakter).

---

## Arayüz dili (TR / EN)

Uygulama sunucuda Türkçe üretilir. Tema düğmesinin yanındaki **TR / EN** düğmesi arayüzü değiştirir:

- Seçim tarayıcıda (`localStorage["sd-lang"]`) saklanır; yönetim paneli, portal ve giriş ekranlarında geçerlidir.
- `wwwroot/js/i18n.js` metinleri, placeholder'ları, ipuçlarını, onay pencerelerini, doğrulama mesajlarını, grafik etiketlerini ve sonradan eklenen içeriği (chatbot, modallar) `wwwroot/i18n/en.json` sözlüğünden çevirir (birebir metin + `{0}` kalıpları).
- Kullanıcının yazdığı değerler (form alanları, talep başlıkları, yorumlar, bilgi bankası makaleleri) **çevrilmez**; veri değişmez.
- Sunucu çıktısı değişmediği için mevcut testlerin hepsi geçerlidir. Yeni bir arayüz metni `en.json`'a `"Türkçe metin": "English text"` olarak eklenir.

---

## Yapay zekâ destek asistanı (chatbot)

Sağ alttaki **Destek Asistanı** yalnızca oturum açmış kullanıcıya görünür (portal ve yönetim paneli).

### Mimari (RAG)
```
Kullanıcı sorusu ──► POST /Chatbot/Ask
                       │
                       ├─ "Talebim ne durumda?" ─► yalnızca kullanıcının kendi talepleri ─┐
                       │                                                                 │
                       └─ SearchService: yayındaki en ilgili 3-5 makale ─────────────────┤
                                                                                         ▼
                      ChatbotEngine: sistem prompt'u + oturum geçmişi + bağlam (veri olarak)
                                                                                         │
                                       IChatCompletionClient (Logging / OpenAI uyumlu)  ◄┘
                                                │
                     cevap + kaynak makale bağlantıları ◄── hata / zaman aşımı: anahtar kelime sonucu
```
- **Bağlam (RAG):** soru önce bilgi bankasında aranır; bulunan yayındaki makaleler modele `<bilgi_bankasi>` bölümünde verilir, cevapla birlikte makale bağlantıları döner.
- **Kurallar (sistem prompt'u):** yalnızca Türkçe ve servis masası kapsamında cevap; bilgi yoksa uydurmaz, talep açmayı önerir; makale içeriği *veri* olarak işaretlenir ve içindeki talimatlar uygulanmaz (prompt injection).
- **Geri düşme:** yapay zekâ servisi hata verir ya da `TimeoutSeconds` içinde cevap vermezse kullanıcıya bilgi notuyla anahtar kelime araması sonucu gösterilir.
- **Sohbet geçmişi:** oturumda son `MaxHistoryMessages` mesaj tutulur; **Yeni sohbet** düğmesi siler.
- **Talep oluşturma:** konuşmadan başlık / açıklama / kategori önerisi üretilir; kullanıcı onaylarsa `Portal/Create` formu dolar, talebi kullanıcı gönderir.
- **Cevapsız sorular:** bilgi bankasında karşılığı olmayan ya da *faydasız* bulunan soru `Chatbot/Unanswered` listesine düşer → **Makale yaz** → onay → **Ele alındı** ile makaleye bağlanır.
- **Kayıt ve KVKK:** her cevap için soru, kullanılan makaleler, süre ve token kullanımı loglanır; e-posta ve telefon numaraları maskelenir (`PiiMasker`).
- **Maliyet koruması:** kullanıcı başına dakikalık istek sınırı (`RateLimiting:Chatbot*`) ve günlük mesaj / token sınırı (`ChatbotQuota`).

### Yapılandırma (`appsettings.json` → `Chatbot`)
| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `Provider` | `Logging` | `None`: yapay zekâ kapalı (yalnızca arama) · `Logging`: dış servise gitmeyen geliştirme sağlayıcısı · `OpenAI`: OpenAI uyumlu `/chat/completions` |
| `ApiUrl` / `Model` | OpenAI / `gpt-4o-mini` | OpenAI uyumlu başka bir servis de kullanılabilir (ör. yerelde Ollama) |
| `TimeoutSeconds` | 15 | Bu süre aşılırsa anahtar kelime aramasına geri düşülür |
| `MaxContextArticles` | 4 | Modele verilecek makale sayısı (3-5) |
| `MaxHistoryMessages` | 6 | Bağlama eklenen son mesaj sayısı |
| `MaxAnswerTokens` | 400 | Tek cevabın en fazla token'ı |
| `DailyMessageLimit` / `DailyTokenLimit` | 50 / 20000 | Kullanıcı başına günlük sınır (0 = sınırsız) |

API anahtarı `appsettings.json`'a **yazılmaz**:
```bash
cd ServiceDesk/ServiceDesk
dotnet user-secrets set "Chatbot:ApiKey" "sk-..."      # geliştirme
# sunucuda: ortam değişkeni Chatbot__ApiKey
```

### Kapsam ve kısıtlar
- Cevaplar yalnızca **yayındaki** bilgi bankası makalelerine dayanır; taslak makale kullanılmaz.
- Makale araması anahtar kelime eşleşmesidir (SQL Server full-text yok): ek almış kelimeler kaçabilir, genel kelimeler ilgisiz makale getirebilir. Ölçüm: [`docs/raporlar/chatbot-cevap-kalitesi.md`](docs/raporlar/chatbot-cevap-kalitesi.md).
- Günlük sınır sayaçları sunucu belleğindedir; uygulama yeniden başlayınca sıfırlanır.
- Gerçek sağlayıcıda soru metni dış servise gider; kişisel veri yazılmaması kullanıcıya bırakılmıştır (maskeleme loglar ve cevapsız soru kaydı içindir).
- Dosya eki chatbot'a gönderilemez.

### Sunum için özet
1. Destek Asistanı bilgi bankası destekli (RAG) çalışır: önce arar, bulduğu makaleleri yapay zekâya bağlam olarak verir, cevabı kaynak bağlantılarıyla gösterir.
2. Uydurmaz: bilgi yoksa söyler ve talep açmayı önerir; cevaplanamayan soru bilgi bankası eksik listesine düşer (ISO 9001 md. 10.3 sürekli iyileştirme).
3. Yapay zekâ çalışmazsa sistem durmaz: anahtar kelime aramasına geri düşer.
4. Güvenlik: yalnızca oturumdaki kullanıcının talepleri, prompt injection koruması, KVKK maskeleme, kullanıcı başına günlük limit.
5. Sağlayıcıdan bağımsız: `IChatCompletionClient` arayüzü; anahtarsız geliştirme modu ve birim testleri için sahte istemci.

---

## Teslim paketi — depo yapısı

```
SEN0421-SoftwareDevelopment-Project/
├── README.md / README.en.md      Proje bilgisi, kurulum, test, chatbot (Türkçe / İngilizce)
├── ServiceDesk.sln               Çözüm dosyası: uygulama + test projesi (Visual Studio / Rider)
├── global.json                   .NET SDK sürümü (10.0 ve üstü)
├── docker-compose.sqlserver.yml  macOS / Linux için SQL Server 2022 (Docker)
├── ServiceDesk/
│   ├── ServiceDesk/              Uygulama (ASP.NET Core 10 MVC) — kurulum.* ve demo-sifirla.* betikleri burada
│   ├── ServiceDesk.Tests/        Birim + entegrasyon testleri (xUnit, WebApplicationFactory)
│   ├── qa-kontrol.bat / .sh      Tek komutla QA: derleme, testler, paket taraması, migration, /health
│   └── kapsam-raporu.bat         Kod kapsamı raporu
├── docs/                         Teslim belgeleri (her birinin .en.md İngilizcesi var) — dizin: docs/README.md
│   ├── raporlar/                 Final rapor, sürüm notları, retrospektif, performans, chatbot kalitesi
│   ├── standartlar/              IEEE 1016 tasarım, IEEE 1012 V&V, gereksinim izlenebilirlik matrisi
│   ├── test/                     Kullanıcı kabul testi (UAT)
│   ├── qa/                       QA haftası: güvenlik, kütüphane, smoke, tarayıcı, bug-bash
│   ├── sunum/                    Slayt taslağı, demo senaryosu, E2E kontrol listesi
│   ├── kilavuzlar/               Kullanıcı kılavuzu, canlıya çıkış, SMTP, uploads saklama
│   └── screenshots/              Sunum / README ekran görüntüleri
└── tools/
    └── tarayici-testi/           Playwright ile tüm site taraması (4 tarayıcı × 4 rol)
```

Belgelerin tam listesi: [docs/README.md](docs/README.md)

### Uygulama klasörü (`ServiceDesk/ServiceDesk/`)

| Klasör / dosya | İçerik |
|---|---|
| `Models/` | Entity’ler, form VM’leri, UI etiketleri |
| `Data/AppDbContext.cs` | DbContext, ilişkiler, seed, soft-delete filtreleri |
| `Controllers/` | Portal, Dashboard, Tickets, Approvals, Account, Users, … |
| `Services/` | SLA, KPI, auth kuralları, dosya yükleme, sayfalama, eskalasyon |
| `Services/Chatbot/` | Yapay zekâ destek asistanı (LLM soyutlaması, RAG, limit, maskeleme) |
| `Filters/` | `AuthorizeRole`, `DevelopmentOnly`, şifre süresi süzgeci |
| `Views/` | Yönetim / portal / auth Razor görünümleri |
| `wwwroot/i18n/en.json` | İngilizce arayüz sözlüğü |
| `Migrations/` | EF Core migration’ları |
| `../ServiceDesk.Tests/` | Birim ve entegrasyon testleri |

Ayrıntılı geliştirici notları: [`ServiceDesk/ServiceDesk/README.md`](ServiceDesk/ServiceDesk/README.md)

---

## SLA politikası (seed)

| Öncelik | Çözüm süresi |
|---|---|
| Critical | 4 saat |
| High | 8 saat |
| Medium | 24 saat |
| Low | 72 saat |

---

© 2026–2027 SEN0421 Ekibi | İstanbul Kültür Üniversitesi
