# Go-live (Production) checklist

When the application starts in the Production environment, `ProductionReadiness` performs the automatically checkable part of this list itself. **If there is no connection string or it is LocalDB, the application does not start at all**; other gaps are written to the log as `Canlı ortam uyarısı` (production warning).

## 1. Environment

- [ ] `ASPNETCORE_ENVIRONMENT=Production` (if not set, ASP.NET Core assumes Production anyway)
- [ ] `appsettings.Production.json` on the server; `AllowedHosts` is the real host name (e.g. `servicedesk.iku.edu.tr`), not `*`
- [ ] `Messaging:Email:PublicBaseUrl` is the real `https://` address (links in emails)

## 2. Development conveniences off

| Check | How it is guaranteed | Automated test |
|---|---|---|
| **DevLogin** (password-less sign-in) | `[DevelopmentOnly]`: 404 if the environment is not Development or the request doesn't come from this computer | `CanliOrtamTests.DevLogin_belirtecsiz…`, `DevLogin_belirtecli…` |
| Development box on the sign-in page | Same rule (`DevelopmentOnlyAttribute.IsAllowed`) | `Giris_sayfasinda_gelistirme_kutusu_yoktur` |
| Demo OTP code on screen | Same rule | `Kod_ekraninda_demo_kod_gosterilmez` |
| **DevDataSeeder** (sample data, demo accounts with known passwords) | `Program.cs`: only `IsDevelopment()`; `--seed` fails and exits in other environments | `CanliOrtamTests.Ornek_veri_uretilmedi` |

## 3. HTTPS / HSTS

- [ ] A valid TLS certificate on the server (IIS / Kestrel / reverse proxy)
- [x] `UseHttpsRedirection` and `UseHsts` in Production (Program.cs)
- [x] The session cookie is https-only in Production (`CookieSecurePolicy.Always`), `HttpOnly`, `SameSite=Lax`, test: `Oturum_cerezi_guvenli_ve_HttpOnly`
- [x] `upgrade-insecure-requests` in the CSP (Production), test: `Canli_CSP_guvensiz_istekleri_httpsye_yukseltir`

## 4. Secret management

Secrets are **never** written to `appsettings*.json` (the files are in Git).

| Information | Environment variable (`__` instead of `:`) |
|---|---|
| Database | `ConnectionStrings__DefaultConnection` |
| SMTP user / password | `Messaging__Email__Smtp__UserName`, `Messaging__Email__Smtp__Password` |
| SMS provider | `Messaging__Sms__ApiKey`, `Messaging__Sms__ApiSecret` |
| WhatsApp | `Messaging__WhatsApp__AccessToken` |
| Chatbot | `Chatbot__ApiKey` |

**On the development computer** (`UserSecretsId` is defined in the project; the values live in the user profile and never enter Git):

```bash
cd ServiceDesk/ServiceDesk
dotnet user-secrets set "Messaging:Email:Smtp:UserName" "test@kurum.edu.tr"
dotnet user-secrets set "Messaging:Email:Smtp:Password" "..."
dotnet user-secrets list
```

**On the server (Windows / IIS):** Application pool → Configuration Editor → `environmentVariables`, or:

```powershell
[Environment]::SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Server=...;Database=ServiceDesk;User Id=sd_app;Password=...;Encrypt=True", "Machine")
```

**Linux / Docker:** `-e ConnectionStrings__DefaultConnection=...` or `docker compose` `env_file` (the file outside Git).

- [ ] The database user is not `sa`; it only has `db_datareader`, `db_datawriter` and, for migrations, `db_ddladmin` on this database
- [ ] The empty `ApiKey` / `Password` fields in `appsettings.json` are filled with environment variables on the server

## 5. Database and migrations

- [ ] Step 6 of `qa-kontrol.bat` passed cleanly: the migration chain runs from scratch on an empty DB, `has-pending-model-changes` reports no difference
- [ ] Migration to the production DB: `dotnet ef migrations script --idempotent -o migrate.sql` → the DBA / administrator reviews and runs it (there is **no** automatic migration at application startup)
- [ ] After installation `https://<address>/health` → `"status": "Healthy"`, `"pending": 0`

## 6. Backup

- [ ] SQL Server full backup: daily (at night), 14 days retention. Example:
  ```sql
  BACKUP DATABASE ServiceDesk TO DISK = N'D:\Yedek\ServiceDesk_full.bak' WITH COMPRESSION, CHECKSUM, INIT;
  ```
- [ ] Transaction log backup: hourly (if Recovery Model = FULL)
- [ ] **Attachments** (the `Uploads/` folder) are on disk, not in the database: file backup on the same schedule. A database backup alone does not bring back request attachments
- [ ] A **restore test** once a month: the backup is restored on a separate test server and `/health` + sign-in are tried (a backup that cannot be restored is not a backup)
- [ ] `Logs/` folder: 30 days (`FileLogging:RetainDays`); the audit log (`AuditLogs`) stays permanently in the database

## 7. Monitoring

- [ ] `/health` is monitored every minute (503 = no database, `Degraded` = pending migration)
- [ ] Daily check of `[ERR]` / `[CRT]` lines in `Logs/servicedesk-*.log`; the **tracking number** a user reports is searched in this file
- [ ] Email queue: the "Failed" count on Admin → Email / SMS queue must be 0

## 8. Out-of-scope (simulation) components

SMS, WhatsApp and antivirus are **simulated** in this project (`Provider = Logging`). In production these channels do not really send until a real provider is connected; ProductionReadiness writes this as a warning at startup. Details: [smtp-ve-simulasyon.en.md](smtp-ve-simulasyon.en.md).
