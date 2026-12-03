# ServiceDesk – ISO 9001 IT Servis Masası (SDS-07)

**Dil:** Türkçe · [English](README.en.md)

.NET 10 (LTS) · ASP.NET Core 10 MVC + Entity Framework Core (Code First) + SQL Server LocalDB + Bootstrap 5

## Kurulum (tek tık)
**Windows:** `kurulum.bat` dosyasına çift tıkla.
**macOS / Linux:** `chmod +x kurulum.sh` ve `./kurulum.sh`

Ardından:

```
dotnet run
```

> `kurulum.sh` aynı adımları yapar (restore → `dotnet-ef` 10.0.14 → bekleyen model değişikliği kontrolü → `database update`). LocalDB Windows'a özgü olduğu için macOS / Linux'ta bağlantı dizesi değiştirilmelidir: Docker içinde SQL Server ya da SQLite. İki seçeneğin adımları `kurulum.sh` dosyasının başındaki açıklamada yazılı. Kök README’deki Docker SQL Server bölümü adım adım yolu verir.

## Kurulum doğrulama (Windows + macOS)

Kurulumdan sonra uygulamanın ayakta ve veritabanına bağlı olduğunu doğrulayın:

| Adım | Windows | macOS / Linux |
|---|---|---|
| 1. Kurulum | `kurulum.bat` | `chmod +x kurulum.sh && ./kurulum.sh` |
| 2. DB (gerekirse) | LocalDB varsayılan | `docker compose -f ../../docker-compose.sqlserver.yml up -d` + `ConnectionStrings__DefaultConnection` (kök README) |
| 3. Çalıştır | `dotnet run` | `dotnet run` |
| 4. Sağlık | Tarayıcı: `http://localhost:5220/health` | Aynı adres |
| 5. Beklenen JSON | `"status": "Healthy"`, `"databaseConnected": true`, `"pending": 0` | Aynı |
| 6. Giriş | Demo hesaplarla `/Account/Login` (Development) | Aynı |

`Unhealthy` / `Degraded` anlamları kök `README.md` → *Kurulum doğrulama: `/health`* tablosunda.

## Kurulum (elle)
```
dotnet restore
dotnet tool restore
dotnet ef database update
dotnet run
```
> Gerekli: .NET 10 SDK (`dotnet --list-sdks` → 10.0.x).

## Demo veritabanını sıfırlama
Demoyu ya da bir test senaryosunu temiz veriyle baştan koşmak için: veritabanı silinir, migration'lar baştan uygulanır, örnek veri yeniden üretilir.

```
demo-sifirla.bat            # Windows
./demo-sifirla.sh           # macOS / Linux (önce: chmod +x demo-sifirla.sh)
```

> ⚠️ **Veritabanındaki bütün veri kalıcı olarak silinir** (talepler, kullanıcılar, ekler, denetim kayıtları). Geri alınamaz. Script önce onay sorar; onay verilmezse veritabanına dokunulmaz.

Yük denemesi için hedeflenen talep sayısı parametre olarak verilir:

```
demo-sifirla.bat 1000       # Windows
./demo-sifirla.sh 1000      # macOS / Linux
```

| Ayar | Nerede | Varsayılan |
|---|---|---|
| `DevData:SeedTicketCount` | `appsettings.Development.json` | `0` = bugünkü hacim (18 talep) |
| `DevData__SeedTicketCount` | ortam değişkeni (script bunu kullanır) | — |

`DevDataSeeder` talepleri `ChunkSize` (250) parçalar hâlinde yazar ve her parçadan sonra change tracker'ı boşaltır; 1000 talep yaklaşık 28 saniyede üretilir. `Random` tohumu sabit olduğu için aynı hedef sayısı her sıfırlamada aynı veriyi verir. Üretilen talep sayısı 18'i aştığında açılış tarihleri daha geniş bir aralığa yayılır (hedefin sekizde biri kadar gün, en çok 365) — aksi halde bütün kayıtlar aynı haftaya yığılır ve KPI eğilim grafikleri anlamsız görünür.

Veritabanını silmeden yalnızca örnek veri üretmek için:

```
dotnet run -- --seed
```

Bu anahtar web sunucusunu hiç başlatmaz, veriyi üretip çıkar ve yalnızca Development ortamında çalışır (başka ortamda hata verip `1` ile çıkar).

## Testler
```
cd ..
dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj
```
Entegrasyon testleri (`ServiceDesk.Tests/Integration`) uygulamayı `WebApplicationFactory` ile bellekte SQLite üzerinde çalıştırır; SQL Server gerekmez. Kapsam raporu: `..\kapsam-raporu.bat`.

## Uygulama bölümleri
| Bölüm | Adres | Kim kullanır |
|---|---|---|
| Karşılama | `/` | Herkes (giriş noktası) |
| Giriş + OTP | `/Account/Login` | Herkes |
| Şifre sıfırlama | `/Account/ForgotPassword` | Herkes |
| Kullanıcı Portalı | `/Portal` | Son kullanıcı: talep açar, dosya / ekran görüntüsü yükler, takip eder, anket doldurur |
| Bilgi Bankası | `/Knowledge` | Herkes (yazma: Destek/Yönetici) |
| Yönetim Paneli | `/Dashboard` | Yönetici / Destek: KPI, onaylar, atama, anketler |
| Talepler | `/Tickets` | Destek / Yönetici (filtre + sayfalama + toplu atama) |
| Arşiv | `/Tickets/Archived` | Destek / Yönetici (soft-delete edilmiş talepler) |
| SLA politikaları | `/SlaPolicies` | Yalnızca Yönetici |
| Mesai takvimleri | `/SlaCalendars` | Yalnızca Yönetici |
| Profil | `/Profile` | Oturum açmış herkes |
| Destek Asistanı (chatbot) | sağ alttaki düğme · `ChatbotController` (`/Chatbot/Ask`) | Oturum açmış herkes |
| Cevapsız sorular | `/Chatbot/Unanswered` | Destek / Yönetici |

## Auth ve roller
- Akış: e-posta + şifre → OTP kanalı (SMS/WhatsApp simülasyonu) → 6 haneli kod → oturum
- OTP sonrası yönlendirme: `Admin`/`Agent` → `Dashboard`, `User` → `Portal`
- Yetki: `[AuthorizeRole(...)]` — yönetim controller’ları yalnızca Destek/Yönetici
- DevLogin ve OTP demo kodu: yalnızca Development + bu bilgisayar (`DevelopmentOnlyAttribute`)
- E-posta gönderimi: `LoggingEmailSender` (SMTP yok; bağlantı Development’ta ekranda gösterilebilir)
- Yeni şifre kuralı (`PasswordRules`): en az 8 karakter + büyük/küçük harf + rakam + özel karakter

## Oturum (session) kuralları
Değerler `appsettings.json` → `Auth` bölümünden değiştirilebilir.

| Kural | Varsayılan |
|---|---|
| İşlem yapılmazsa oturum kapanır | 30 dk (2 dk kala uyarı penceresi) |
| Oturumun en uzun süresi | 8 saat |
| Şifreden sonra OTP adımı için süre | 10 dk |
| Kodun geçerliliği | 5 dk |
| "Tekrar gönder" bekleme süresi | 30 sn |
| Bir girişte en fazla kod gönderimi | 4 |
| Aynı kod için en fazla hatalı deneme | 5 |

## SLA ve eskalasyon
| Öncelik | Çözüm süresi |
|---|---|
| Critical | 4 saat |
| High | 8 saat |
| Medium | 24 saat |
| Low | 72 saat |

`SlaMonitorService` dakikada bir tarar: yaklaşan SLA uyarısı, ihlal işareti, uygunsuzluk kaydı ve eskalasyon kuralına göre **yeniden atama + bildirim** (hedef rolde en az açık talebi olan aktif hesap).

## Önemli davranışlar
- **Soft-delete:** Talep silinmez; arşivlenir. Normal listelerde görünmez; `/Tickets/Archived` ve detayda salt okunur açılır.
- **Sayfalama:** Talepler, kullanıcılar, bilgi bankası, anketler — sayfa başına 20 (`Paging` / `_Pager`).
- **Dosya yükleme:** Uzantı + içerik imzası (`UploadPolicy`); görseller güvenli başlıklarla sunulur.
- **Uploads saklama:** Kaldırılan ek soft-delete edilir; `Uploads:Retention` süresi dolunca `AttachmentRetentionService` kalıcı siler. Sahipsiz tarama: `OrphanScan` (varsayılan yalnızca rapor). Ayrıntı: [`docs/kilavuzlar/uploads-saklama-politikasi.md`](../../docs/kilavuzlar/uploads-saklama-politikasi.md).
- **SLA yönetimi:** Admin ekranları `/SlaPolicies` (politika sürümleri) ve `/SlaCalendars` (mesai / tatil).
- **Eşzamanlı düzenleme:** `Ticket.RowVersion` + `TicketConcurrency`.
- **Katalog:** Kategori / birim / ekip adları benzersiz; ekip lideri yalnızca aktif Agent/Admin.
- **Chatbot:** `ChatbotController` + `Services/Chatbot/` — bilgi bankası destekli RAG cevabı; hata / zaman aşımında anahtar kelime aramasına geri düşer. Üretim LLM için API anahtarı gerekir (`Chatbot:ApiKey`). Ayrıntılar: kök `README.md` → *Yapay zekâ destek asistanı*.

## Klasör yapısı
| Dosya / klasör | İçerik |
|---|---|
| `Models/Entities.cs` | Ticket, Attachment, SlaPolicy, AppUser, Change*, Survey*, NC, Knowledge + enum’lar |
| `Models/Ui.cs` | Etiket renkleri ve Türkçe metinler |
| `Data/AppDbContext.cs` | DbContext, ilişkiler, seed, soft-delete query filter |
| `Data/DevDataSeeder.cs` | Development demo kullanıcı / örnek veri (ölçeklenebilir: `DevData:SeedTicketCount`) |
| `kurulum.bat` / `kurulum.sh` | Tek tık kurulum (Windows / macOS-Linux) |
| `demo-sifirla.bat` / `demo-sifirla.sh` | Demo veritabanını sıfırla (drop + migrate + seed) |
| `Services/SlaMonitorService.cs` | SLA tarama + eskalasyon (arka plan) |
| `Services/SlaCalculator.cs` / `TicketSlaService.cs` | İş takvimi ile SLA süreleri |
| `Services/UploadPolicy.cs` / `FileStorage.cs` | Dosya doğrulama ve saklama |
| `Services/PasswordRules.cs` / `PhoneRules.cs` / `CatalogRules.cs` | Doğrulama kuralları |
| `Services/Paging.cs` | Ortak sayfalama |
| `Services/Chatbot/` | Chatbot: `IChatCompletionClient` (Logging / OpenAI), `ChatbotEngine` (prompt + RAG + geri düşme), `ChatbotQuota`, `PiiMasker` |
| `Controllers/ChatbotController.cs` | Chatbot uçları + cevapsız sorular |
| `Views/Shared/_ChatbotPartial.cshtml` + `wwwroot/js/chatbot.js` | Chatbot arayüzü |
| `Services/TicketConcurrency.cs` | Eşzamanlı düzenleme |
| `Services/ApprovalPolicy.cs` / `TicketWorkflow.cs` | Onay ve durum geçişleri |
| `Services/NotificationService.cs` | Uygulama içi (+ e-posta stub) bildirimler |
| `Services/EmailSender.cs` | Loglayan e-posta gönderici |
| `Filters/AuthorizeRoleAttribute.cs` | Rol bazlı erişim |
| `Filters/DevelopmentOnlyAttribute.cs` | DevLogin / demo OTP kilidi |
| `Controllers/PortalController.cs` | Kullanıcı portalı |
| `Controllers/TicketsController.cs` | Liste, detay, atama, durum, arşiv |
| `Controllers/ApprovalsController.cs` | Değişiklik onay / red |
| `Controllers/AccountController.cs` | Giriş, OTP, şifre sıfırlama |
| `Controllers/UsersController.cs` | Kullanıcı CRUD + giriş denemeleri (Admin) |
| `Controllers/CatalogController.cs` | Kategori / birim / ekip |
| `Controllers/EscalationRulesController.cs` | Eskalasyon kuralları |
| `Controllers/KnowledgeController.cs` | Bilgi bankası |
| `Controllers/NonconformitiesController.cs` | Uygunsuzluklar |
| `Controllers/SurveysController.cs` | Memnuniyet anket sonuçları |
| `Views/Shared/_Layout.cshtml` | Yönetim paneli (sidebar) |
| `Views/Shared/_PortalLayout.cshtml` | Kullanıcı portalı |
| `Views/Shared/_AuthLayout.cshtml` | Giriş / OTP |
| `Views/Shared/_Pager.cshtml` | Ortak sayfalama çubuğu |
| `Views/Shared/_SessionTimeout.cshtml` | Oturum süresi uyarısı |
| `wwwroot/css/theme.css` | Ortak tema değişkenleri |
| `wwwroot/css/site.css` / `auth.css` | Panel, portal, giriş stilleri |
| `wwwroot/js/site.js` / `auth.js` / `upload.js` | Menü, OTP UI, sürükle-bırak yükleme |
| `wwwroot/js/i18n.js` + `wwwroot/i18n/en.json` | İngilizce arayüz (çevirici + sözlük) |
| `Views/Shared/_ThemeToggle.cshtml` | Tema ve dil (TR / EN) düğmeleri |
| `Uploads/` | Yüklenen dosyalar (git’e eklenmez) |

## Demo hesaplar (Development)
| E-posta | Şifre | Rol |
|---|---|---|
| `admin@servicedesk.local` | `admin123` | Yönetici |
| `agent@servicedesk.local` | `agent123` | Destek |
| `user@servicedesk.local` | `user123` | Kullanıcı |

## Paketler
- Chart.js 4.4.1 (`wwwroot/lib/chartjs`, yerel)
- Microsoft.EntityFrameworkCore.SqlServer 10.0.14
- Microsoft.EntityFrameworkCore.Design 10.0.14
- Microsoft.EntityFrameworkCore.Tools 10.0.14
- dotnet-ef 10.0.14 (yerel araç, `.config/dotnet-tools.json`)
