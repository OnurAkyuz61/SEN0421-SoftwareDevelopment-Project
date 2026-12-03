# Canlıya çıkış (Production) kontrol listesi

Uygulama Production ortamında açılırken `ProductionReadiness` bu listenin otomatik kontrol edilebilen kısmını kendisi yapar. **Bağlantı dizesi yoksa veya LocalDB ise uygulama hiç açılmaz**; diğer eksikler günlüğe `Canlı ortam uyarısı` olarak yazılır.

## 1. Ortam

- [ ] `ASPNETCORE_ENVIRONMENT=Production` (tanımlı değilse ASP.NET Core zaten Production kabul eder)
- [ ] `appsettings.Production.json` sunucuda; `AllowedHosts` gerçek alan adı (ör. `servicedesk.iku.edu.tr`), `*` değil
- [ ] `Messaging:Email:PublicBaseUrl` gerçek `https://` adresi (e-postalardaki bağlantılar)

## 2. Geliştirme kolaylıkları kapalı

| Kontrol | Nasıl güvence altında | Otomatik test |
|---|---|---|
| **DevLogin** (şifresiz giriş) | `[DevelopmentOnly]`: ortam Development değilse ya da istek bu bilgisayardan gelmiyorsa 404 | `CanliOrtamTests.DevLogin_belirtecsiz…`, `DevLogin_belirtecli…` |
| Giriş sayfasındaki geliştirme kutusu | Aynı kural (`DevelopmentOnlyAttribute.IsAllowed`) | `Giris_sayfasinda_gelistirme_kutusu_yoktur` |
| Ekranda demo OTP kodu | Aynı kural | `Kod_ekraninda_demo_kod_gosterilmez` |
| **DevDataSeeder** (örnek veri, bilinen şifreli demo hesaplar) | `Program.cs`: yalnızca `IsDevelopment()`; `--seed` başka ortamda hata verip çıkar | `CanliOrtamTests.Ornek_veri_uretilmedi` |

## 3. HTTPS / HSTS

- [ ] Sunucuda geçerli TLS sertifikası (IIS / Kestrel / ters vekil)
- [x] `UseHttpsRedirection` ve Production'da `UseHsts` (Program.cs)
- [x] Oturum çerezi Production'da yalnızca https (`CookieSecurePolicy.Always`), `HttpOnly`, `SameSite=Lax`, test: `Oturum_cerezi_guvenli_ve_HttpOnly`
- [x] CSP'de `upgrade-insecure-requests` (Production), test: `Canli_CSP_guvensiz_istekleri_httpsye_yukseltir`

## 4. Gizli bilgi yönetimi

Gizli bilgi **hiçbir zaman** `appsettings*.json`'a yazılmaz (dosyalar Git'te).

| Bilgi | Ortam değişkeni (`:` yerine `__`) |
|---|---|
| Veritabanı | `ConnectionStrings__DefaultConnection` |
| SMTP kullanıcı / şifre | `Messaging__Email__Smtp__UserName`, `Messaging__Email__Smtp__Password` |
| SMS sağlayıcı | `Messaging__Sms__ApiKey`, `Messaging__Sms__ApiSecret` |
| WhatsApp | `Messaging__WhatsApp__AccessToken` |
| Chatbot | `Chatbot__ApiKey` |

**Geliştirme bilgisayarında** (projede `UserSecretsId` tanımlı; değerler kullanıcı profilinde durur, Git'e girmez):

```bash
cd ServiceDesk/ServiceDesk
dotnet user-secrets set "Messaging:Email:Smtp:UserName" "test@kurum.edu.tr"
dotnet user-secrets set "Messaging:Email:Smtp:Password" "..."
dotnet user-secrets list
```

**Sunucuda (Windows / IIS):** Uygulama havuzu → Yapılandırma Düzenleyicisi → `environmentVariables`, ya da:

```powershell
[Environment]::SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Server=...;Database=ServiceDesk;User Id=sd_app;Password=...;Encrypt=True", "Machine")
```

**Linux / Docker:** `-e ConnectionStrings__DefaultConnection=...` ya da `docker compose` `env_file` (dosya Git dışında).

- [ ] Veritabanı kullanıcısı `sa` değil; yalnızca bu veritabanında `db_datareader`, `db_datawriter` ve migration için `db_ddladmin` yetkisi var
- [ ] `appsettings.json`'daki boş `ApiKey` / `Password` alanları sunucuda ortam değişkeniyle dolduruldu

## 5. Veritabanı ve migration

- [ ] `qa-kontrol.bat` 6. adım temiz geçti: migration zinciri boş DB'de baştan çalışıyor, `has-pending-model-changes` fark yok diyor
- [ ] Canlı DB'ye migration: `dotnet ef migrations script --idempotent -o migrate.sql` → DBA / yönetici gözden geçirip çalıştırır (uygulama açılışında otomatik migration **yok**)
- [ ] Kurulumdan sonra `https://<adres>/health` → `"status": "Healthy"`, `"pending": 0`

## 6. Yedekleme

- [ ] SQL Server tam yedek: günlük (gece), 14 gün saklama. Örnek:
  ```sql
  BACKUP DATABASE ServiceDesk TO DISK = N'D:\Yedek\ServiceDesk_full.bak' WITH COMPRESSION, CHECKSUM, INIT;
  ```
- [ ] İşlem günlüğü (log) yedeği: saatlik (Recovery Model = FULL ise)
- [ ] **Ekler** (`Uploads/` klasörü) veritabanında değil diskte: aynı zamanlamayla dosya yedeği. Veritabanı yedeği tek başına talep eklerini geri getirmez
- [ ] Ayda bir **geri yükleme denemesi**: yedek, ayrı bir test sunucusuna açılır ve `/health` + giriş denenir (geri yüklenemeyen yedek yedek sayılmaz)
- [ ] `Logs/` klasörü: 30 gün (`FileLogging:RetainDays`); denetim kaydı (`AuditLogs`) veritabanında kalıcı

## 7. İzleme

- [ ] `/health` dakikada bir izleniyor (503 = veritabanı yok, `Degraded` = bekleyen migration)
- [ ] `Logs/servicedesk-*.log` içinde `[ERR]` / `[CRT]` satırları için günlük kontrol; kullanıcının ilettiği **takip numarası** bu dosyada aranır
- [ ] E-posta kuyruğu: Yönetim → E-posta / SMS kuyruğu ekranında "Başarısız" sayısı 0 olmalı

## 8. Kapsam dışı (simülasyon) bileşenler

SMS, WhatsApp ve antivirüs bu projede **simülasyondur** (`Provider = Logging`). Canlıda gerçek sağlayıcı bağlanana kadar bu kanallar gerçek gönderim yapmaz; ProductionReadiness bunu açılışta uyarı olarak yazar. Ayrıntı: [smtp-ve-simulasyon.md](smtp-ve-simulasyon.md).
