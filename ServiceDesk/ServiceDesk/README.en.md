# ServiceDesk – ISO 9001 IT Service Desk (SDS-07)

**Language:** English · [Türkçe](README.md)

.NET 10 (LTS) · ASP.NET Core 10 MVC + Entity Framework Core (Code First) + SQL Server LocalDB + Bootstrap 5

## Setup (one click)
**Windows:** double-click `kurulum.bat`.
**macOS / Linux:** `chmod +x kurulum.sh` and `./kurulum.sh`

Then:

```
dotnet run
```

> `kurulum.sh` does the same steps (restore → `dotnet-ef` 10.0.14 → pending model change check → `database update`). LocalDB is Windows-specific, so on macOS / Linux the connection string must be changed: SQL Server in Docker or SQLite. The steps for both options are written in the comment at the top of `kurulum.sh`. The Docker SQL Server section in the root README gives the step-by-step path.

## Setup verification (Windows + macOS)

After setup, verify that the application is up and connected to the database:

| Step | Windows | macOS / Linux |
|---|---|---|
| 1. Setup | `kurulum.bat` | `chmod +x kurulum.sh && ./kurulum.sh` |
| 2. DB (if needed) | LocalDB by default | `docker compose -f ../../docker-compose.sqlserver.yml up -d` + `ConnectionStrings__DefaultConnection` (root README) |
| 3. Run | `dotnet run` | `dotnet run` |
| 4. Health | Browser: `http://localhost:5220/health` | Same address |
| 5. Expected JSON | `"status": "Healthy"`, `"databaseConnected": true`, `"pending": 0` | Same |
| 6. Sign in | `/Account/Login` with the demo accounts (Development) | Same |

The meanings of `Unhealthy` / `Degraded` are in the root `README.en.md` → *Setup verification: `/health`* table.

## Setup (manual)
```
dotnet restore
dotnet tool restore
dotnet ef database update
dotnet run
```
> Required: .NET 10 SDK (`dotnet --list-sdks` → 10.0.x).

## Resetting the demo database
To run the demo or a test scenario again from scratch with clean data: the database is deleted, migrations are applied from the beginning and the sample data is generated again.

```
demo-sifirla.bat            # Windows
./demo-sifirla.sh           # macOS / Linux (first: chmod +x demo-sifirla.sh)
```

> ⚠️ **All data in the database is permanently deleted** (requests, users, attachments, audit records). It cannot be undone. The script asks for confirmation first; without confirmation the database is not touched.

For a load test, the target number of requests is given as a parameter:

```
demo-sifirla.bat 1000       # Windows
./demo-sifirla.sh 1000      # macOS / Linux
```

| Setting | Where | Default |
|---|---|---|
| `DevData:SeedTicketCount` | `appsettings.Development.json` | `0` = today's volume (18 requests) |
| `DevData__SeedTicketCount` | environment variable (used by the script) | — |

`DevDataSeeder` writes the requests in `ChunkSize` (250) chunks and clears the change tracker after each chunk; 1000 requests are generated in about 28 seconds. Because the `Random` seed is fixed, the same target number gives the same data on every reset. When the number of generated requests exceeds 18, the opening dates are spread over a wider range (one eighth of the target in days, at most 365) — otherwise all records pile up in the same week and the KPI trend charts look meaningless.

To only generate sample data without deleting the database:

```
dotnet run -- --seed
```

This switch never starts the web server; it generates the data and exits, and only works in the Development environment (in other environments it fails and exits with `1`).

## Tests
```
cd ..
dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj
```
The integration tests (`ServiceDesk.Tests/Integration`) run the application with `WebApplicationFactory` on in-memory SQLite; no SQL Server is needed. Coverage report: `..\kapsam-raporu.bat`.

## Application sections
| Section | Address | Who uses it |
|---|---|---|
| Welcome | `/` | Everyone (entry point) |
| Sign-in + OTP | `/Account/Login` | Everyone |
| Password reset | `/Account/ForgotPassword` | Everyone |
| User Portal | `/Portal` | End user: opens requests, uploads files / screenshots, tracks them, fills in surveys |
| Knowledge Base | `/Knowledge` | Everyone (writing: Agent/Administrator) |
| Admin Panel | `/Dashboard` | Administrator / Agent: KPI, approvals, assignment, surveys |
| Requests | `/Tickets` | Agent / Administrator (filter + pagination + bulk assignment) |
| Archive | `/Tickets/Archived` | Agent / Administrator (soft-deleted requests) |
| SLA policies | `/SlaPolicies` | Administrator only |
| Business-hours calendars | `/SlaCalendars` | Administrator only |
| Profile | `/Profile` | Everyone signed in |
| Support Assistant (chatbot) | button in the bottom right · `ChatbotController` (`/Chatbot/Ask`) | Everyone signed in |
| Unanswered questions | `/Chatbot/Unanswered` | Agent / Administrator |

## Auth and roles
- Flow: email + password → OTP channel (SMS/WhatsApp simulation) → 6-digit code → session
- Redirect after OTP: `Admin`/`Agent` → `Dashboard`, `User` → `Portal`
- Authorization: `[AuthorizeRole(...)]` — management controllers are Agent/Administrator only
- DevLogin and the OTP demo code: Development + this computer only (`DevelopmentOnlyAttribute`)
- Email sending: `LoggingEmailSender` (no SMTP; the link can be shown on screen in Development)
- New password rule (`PasswordRules`): at least 8 characters + upper/lower case letters + a digit + a special character

## Session rules
Values can be changed in `appsettings.json` → `Auth`.

| Rule | Default |
|---|---|
| Session closes without activity | 30 min (warning dialog 2 min before) |
| Maximum session length | 8 hours |
| Time for the OTP step after the password | 10 min |
| Code validity | 5 min |
| "Resend" wait time | 30 s |
| Maximum code sends per sign-in | 4 |
| Maximum wrong attempts for the same code | 5 |

## SLA and escalation
| Priority | Resolution time |
|---|---|
| Critical | 4 hours |
| High | 8 hours |
| Medium | 24 hours |
| Low | 72 hours |

`SlaMonitorService` scans every minute: approaching-SLA warning, breach flag, nonconformity record and, according to the escalation rule, **reassignment + notification** (the active account in the target role with the fewest open requests).

## Important behaviour
- **Soft delete:** a request is not deleted; it is archived. It does not appear in normal lists; it opens read-only in `/Tickets/Archived` and in the details.
- **Pagination:** requests, users, knowledge base, surveys — 20 per page (`Paging` / `_Pager`).
- **File upload:** extension + content signature (`UploadPolicy`); images are served with safe headers.
- **Uploads retention:** a removed attachment is soft-deleted; when the `Uploads:Retention` period ends, `AttachmentRetentionService` deletes it permanently. Orphan scan: `OrphanScan` (report only by default). Details: [`docs/kilavuzlar/uploads-saklama-politikasi.en.md`](../../docs/kilavuzlar/uploads-saklama-politikasi.en.md).
- **SLA management:** admin screens `/SlaPolicies` (policy versions) and `/SlaCalendars` (business hours / holidays).
- **Concurrent editing:** `Ticket.RowVersion` + `TicketConcurrency`.
- **Catalog:** category / department / team names are unique; a team lead can only be an active Agent/Admin.
- **Chatbot:** `ChatbotController` + `Services/Chatbot/` — knowledge-base-backed RAG answer; falls back to keyword search on error / timeout. A production LLM needs an API key (`Chatbot:ApiKey`). Details: root `README.en.md` → *AI support assistant*.
- **Interface language:** the TR / EN button (`Views/Shared/_ThemeToggle.cshtml`) stores the choice in the browser; `wwwroot/js/i18n.js` translates the screen from `wwwroot/i18n/en.json`. User-entered values are not translated.

## Folder structure
| File / folder | Content |
|---|---|
| `Models/Entities.cs` | Ticket, Attachment, SlaPolicy, AppUser, Change*, Survey*, NC, Knowledge + enums |
| `Models/Ui.cs` | Label colors and Turkish texts |
| `Data/AppDbContext.cs` | DbContext, relationships, seed, soft-delete query filter |
| `Data/DevDataSeeder.cs` | Development demo users / sample data (scalable: `DevData:SeedTicketCount`) |
| `kurulum.bat` / `kurulum.sh` | One-click setup (Windows / macOS-Linux) |
| `demo-sifirla.bat` / `demo-sifirla.sh` | Reset the demo database (drop + migrate + seed) |
| `Services/SlaMonitorService.cs` | SLA scan + escalation (background) |
| `Services/SlaCalculator.cs` / `TicketSlaService.cs` | SLA times with the business calendar |
| `Services/UploadPolicy.cs` / `FileStorage.cs` | File validation and storage |
| `Services/PasswordRules.cs` / `PhoneRules.cs` / `CatalogRules.cs` | Validation rules |
| `Services/Paging.cs` | Shared pagination |
| `Services/Chatbot/` | Chatbot: `IChatCompletionClient` (Logging / OpenAI), `ChatbotEngine` (prompt + RAG + fallback), `ChatbotQuota`, `PiiMasker` |
| `Controllers/ChatbotController.cs` | Chatbot endpoints + unanswered questions |
| `Views/Shared/_ChatbotPartial.cshtml` + `wwwroot/js/chatbot.js` | Chatbot interface |
| `Services/TicketConcurrency.cs` | Concurrent editing |
| `Services/ApprovalPolicy.cs` / `TicketWorkflow.cs` | Approval and status transitions |
| `Services/NotificationService.cs` | In-app (+ email stub) notifications |
| `Services/EmailSender.cs` | Logging email sender |
| `Filters/AuthorizeRoleAttribute.cs` | Role-based access |
| `Filters/DevelopmentOnlyAttribute.cs` | DevLogin / demo OTP lock |
| `Controllers/PortalController.cs` | User portal |
| `Controllers/TicketsController.cs` | List, details, assignment, status, archive |
| `Controllers/ApprovalsController.cs` | Change approval / rejection |
| `Controllers/AccountController.cs` | Sign-in, OTP, password reset |
| `Controllers/UsersController.cs` | User CRUD + sign-in attempts (Admin) |
| `Controllers/CatalogController.cs` | Category / department / team |
| `Controllers/EscalationRulesController.cs` | Escalation rules |
| `Controllers/KnowledgeController.cs` | Knowledge base |
| `Controllers/NonconformitiesController.cs` | Nonconformities |
| `Controllers/SurveysController.cs` | Satisfaction survey results |
| `Views/Shared/_Layout.cshtml` | Admin panel (sidebar) |
| `Views/Shared/_PortalLayout.cshtml` | User portal |
| `Views/Shared/_AuthLayout.cshtml` | Sign-in / OTP |
| `Views/Shared/_Pager.cshtml` | Shared pagination bar |
| `Views/Shared/_SessionTimeout.cshtml` | Session timeout warning |
| `Views/Shared/_ThemeToggle.cshtml` | Theme and language (TR / EN) buttons |
| `wwwroot/css/theme.css` | Shared theme variables (light / dark) |
| `wwwroot/css/site.css` / `auth.css` | Panel, portal, sign-in styles |
| `wwwroot/js/site.js` / `auth.js` / `upload.js` | Menu, OTP UI, drag-and-drop upload |
| `wwwroot/js/i18n.js` + `wwwroot/i18n/en.json` | English interface (translator + dictionary) |
| `Uploads/` | Uploaded files (not added to git) |

## Demo accounts (Development)
| Email | Password | Role |
|---|---|---|
| `admin@servicedesk.local` | `admin123` | Administrator |
| `agent@servicedesk.local` | `agent123` | Agent |
| `user@servicedesk.local` | `user123` | User |

## Packages
- Chart.js 4.4.1 (`wwwroot/lib/chartjs`, local)
- Microsoft.EntityFrameworkCore.SqlServer 10.0.14
- Microsoft.EntityFrameworkCore.Design 10.0.14
- Microsoft.EntityFrameworkCore.Tools 10.0.14
- dotnet-ef 10.0.14 (local tool, `.config/dotnet-tools.json`)
