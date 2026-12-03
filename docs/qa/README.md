# QA / bug-bash week — Rana Neslihan Kurt


**Week:** 30 November – 6 December 2026 · **Scope:** whole-site check, security, go-live readiness, smoke tests

## Status summary

| Status | Meaning |
|---|---|
| ✅ Done | Code / document / tool delivered |
| 🧪 To run | The automated test or tool was **written**; to be run on your computer with `qa-kontrol.bat` / `tarayici_testi.py` and the results entered into the bug list. The code could not be built here because this session had no access to .NET and NuGet |
| 👤 Manual | Needs a human (real Safari, presentation rehearsal, team meeting) |

| # | Task | Status | Delivered |
|---|---|---|---|
| 1 | Bug list template (Sheets) | ✅ | Sheets: **SDS Hata Listesi** (Bugs · Test Plan · Browser Matrix · Smoke · Summary) · `hata-listesi-sablonu.csv` |
| 2 | Browser compatibility: Chrome, Safari, Firefox, Edge | ✅ tool · 🧪 · 👤 Safari | `tools/tarayici-testi/` · [tarayici-uyumlulugu.md](tarayici-uyumlulugu.md) |
| 3 | Broken link, 404, console error scan | ✅ tool · 🧪 | Same tool (all links, 4 browsers × 4 roles) |
| 4 | Security headers: CSP, X-Content-Type-Options, X-Frame-Options, Referrer-Policy | ✅ | `Services/SecurityHeaders.cs` (+ Permissions-Policy, COOP, Server header off) |
| 5 | OWASP Top 10: IDOR, XSS, CSRF, open redirect | ✅ **1 high XSS found and fixed** | [guvenlik-incelemesi.md](guvenlik-incelemesi.md) · `GuvenlikTaramasiTests` |
| 6 | NuGet + jQuery / Bootstrap / jquery-validation scan | ✅ **CVE-2025-3573 mitigated** · 🧪 NuGet command | [kutuphane-taramasi.md](kutuphane-taramasi.md) · `qa-kontrol.bat` step 4 |
| 7 | Full re-check of the whole site (role × menu / page / form / filter / pagination / CSV / notification / error page) | ✅ plan · 🧪 | Sheets → **Test Plan** (role × screen scenarios) + scan tool |
| 8 | Prioritization, distribution, regression, closing | ✅ process · 👤 | [bug-bash-sureci.md](bug-bash-sureci.md) |
| 9 | Notification queue: worker, retry, admin screen | ✅ test | `MesajKuyruguSmokeTests` |
| 10 | Approval flow smoke | ✅ (mapped to existing tests) · 👤 rehearsal | [smoke-testleri.md §5](smoke-testleri.md#5-approval-flow) |
| 11 | Escalation smoke | ✅ test | `EskalasyonSmokeTests` (+ `SlaMonitorService.RunOnceAsync`) |
| 12 | Sign-in smoke: lockout, 4 sends, 5 wrong codes, timeout, 8 hours | ✅ test | `GirisVeOturumSmokeTests`, `OtpGonderimSiniriTests`, `MutlakOturumSuresiTests` |
| 13 | Password policy smoke | ✅ test | `SifrePolitikasiSmokeTests` |
| 14 | Concurrent session (1) and ForceLogout | ✅ test | `GirisVeOturumSmokeTests` |
| 15 | macOS / Linux: Docker SQL Server + README | ✅ · 👤 verification on a Mac | `docker-compose.sqlserver.yml`, README → macOS / Linux |
| 16 | Test project ↔ application target framework | ✅ | **Current:** both are `net10.0` (.NET 10 LTS; migrated before delivery because .NET 8 support ended on 10 November 2026). `global.json` requires the .NET 10 SDK. The first check in the QA week was on `net8.0` + `RollForward=Major` |
| 17 | `appsettings.Production.json`, AllowedHosts, user-secrets / environment variables | ✅ | `appsettings.Production.json` · `ProductionReadiness` · [go-live checklist §4](../kilavuzlar/canliya-cikis-kontrol-listesi.md) |
| 18 | DevDataSeeder and DevLogin off in Production: automated test | ✅ **1 bug found and fixed** | `CanliOrtamTests` (the real Program.cs in the Production environment) |
| 19 | Production checklist | ✅ | [docs/kilavuzlar/canliya-cikis-kontrol-listesi.md](../kilavuzlar/canliya-cikis-kontrol-listesi.md) |
| 20 | Writing the log to a file + error page tracking no. ↔ log | ✅ | `Services/FileLogging.cs` · `HataIzlemeKoduTests` |
| 21 | `/health` (DB + migrations) | ✅ | `Services/HealthEndpoint.cs` · `HealthUcuTests` |
| 22 | Migration chain on an empty DB + `has-pending-model-changes` | ✅ script · 🧪 | `qa-kontrol.bat` step 6 (does not touch the real DB) |
| 23 | Pinning the final demo seed data | ✅ | `DemoVeriSabitlemeTests` |
| 24 | Catalog: `applyServiceItem` + inactive / deleted item | ✅ **message improved** | `KatalogSmokeTests` · `CatalogRules.ServiceItemError` |
| 25 | Notification preferences ↔ NotificationDispatcher | ✅ test | `BildirimSmokeTests` |
| 26 | Can critical notifications be turned off? | ✅ **they cannot**, no fix needed | `Kritik_bildirim_tercihle_kapatilamaz_…` |
| 27 | SMTP: Logging ↔ Smtp, test SMTP, retry | ✅ document · 👤 10 min test with Mailpit | [docs/kilavuzlar/smtp-ve-simulasyon.md](../kilavuzlar/smtp-ve-simulasyon.md) |
| 28 | SMS / WhatsApp / email stubs "out of scope – simulation" | ✅ | README + the same document (presentation sentence ready) |
| 29 | DailyDigestService + UnreadCountCache | ✅ test | `BildirimSmokeTests` |

## Bugs found and fixed this week

| No | Priority | Bug | Fix |
|---|---|---|---|
| BUG-001 | **High** | Stored XSS through the file name (delete confirmation `onclick`) | `data-confirm` + `ui-actions.js` + CSP |
| BUG-002 | Medium | jquery-validation 1.19.5 — CVE-2025-3573 | `validation-tr.js` protection (file update recommended) |
| BUG-003 | Low | In production DevLogin returned 400 instead of 404 for a request without a token (leaks that the address exists) | `DevelopmentOnly` → authorization filter |
| BUG-004 | Medium | No CSP / X-Frame-Options / Referrer-Policy | `SecurityHeaders` |
| BUG-005 | Low | "Select a valid service." for an inactive / deleted service item (reason unclear) | `CatalogRules.ServiceItemError` |
| BUG-006 | Medium | Log only on the console; tracking number cannot be verified | `FileLogging` |
| BUG-007 | Medium | No production configuration example; can start in production with LocalDB; AllowedHosts "*" | `appsettings.Production.json` + `ProductionReadiness` |
| BUG-008 | Low | `Server: Kestrel` header | Kestrel `AddServerHeader = false` |
| BUG-009 | Low | No setup verification endpoint | `/health` |

Details, steps and evidence are in Sheets and in [guvenlik-incelemesi.md](guvenlik-incelemesi.md).

## Next (on your computer, ~30 min)

1. `ServiceDesk\qa-kontrol.bat` → `qa-sonuc-*.txt`. If a test breaks, write it in the bug list (first run of the new tests).
2. `dotnet run` + `tools\tarayici-testi\python tarayici_testi.py` → paste `sonuc\hatalar.csv` into Sheets.
3. Thursday: prioritization and distribution ([bug-bash-sureci.md](bug-bash-sureci.md)).

## Changed / added files

**Application:** `Program.cs`, `appsettings.json`, `appsettings.Production.json` (new), `Services/SecurityHeaders.cs` (new), `Services/HealthEndpoint.cs` (new), `Services/FileLogging.cs` (new), `Services/ProductionReadiness.cs` (new), `Services/CatalogRules.cs`, `Services/SlaMonitorService.cs` (`RunOnceAsync`), `Controllers/PortalController.cs`, `Filters/DevelopmentOnlyAttribute.cs`, `wwwroot/js/ui-actions.js` (new), `wwwroot/js/validation-tr.js`, 23 views (nonce, `data-confirm`, `ui-actions.js`)  
**Tests:** `QaOrtak`, `GuvenlikTaramasiTests`, `GirisVeOturumSmokeTests` (+ `OtpGonderimSiniriTests`, `MutlakOturumSuresiTests`), `SifrePolitikasiSmokeTests`, `BildirimSmokeTests` (+ `MesajKuyruguSmokeTests`), `EskalasyonSmokeTests`, `KatalogSmokeTests`, `CanliOrtamTests` (+ `HealthUcuTests`), `HataIzlemeKoduTests`, `QaBirimTests`, `DemoVeriSabitlemeTests`. One line in `ServiceDeskFactory`: file logging off in tests  
**Tool / setup:** `ServiceDesk/qa-kontrol.bat|.sh`, `tools/tarayici-testi/`, `docker-compose.sqlserver.yml`, `global.json`  
**Documents:** `README.md`, `docs/qa/*`, `docs/kilavuzlar/canliya-cikis-kontrol-listesi.md`, `docs/kilavuzlar/smtp-ve-simulasyon.md`
