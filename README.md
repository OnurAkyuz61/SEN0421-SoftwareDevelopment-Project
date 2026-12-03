# ServiceDesk – ISO 9001 IT Service Desk (SDS-07)

[![CI](https://github.com/OnurAkyuz61/sen0421-softwaredevelopment-project/actions/workflows/ci.yml/badge.svg)](https://github.com/OnurAkyuz61/sen0421-softwaredevelopment-project/actions/workflows/ci.yml)


## Project Information

**University:** İstanbul Kültür University  
**Course:** SEN0421 - Software Development with Standards  
**Term:** 2026-2027 Fall Term  
**Project Topic:** IT Service Desk (ISO 9001 focused)  
**Technology:** .NET 10 (LTS) · ASP.NET Core 10 MVC + Entity Framework Core (Code First) + SQL Server LocalDB + Bootstrap 5  
**Project Status:** Final / ready for delivery (Sprints 1–4 completed)  
**Task Manager:** [SEN0421 Project Management & Effort Tracker](https://docs.google.com/spreadsheets/d/12s66pasKcXvweL7JilKvezp6jXVdAZZhSq2FmvtDq34/edit?gid=0#gid=0) (Business Analyst — Google Sheets)

---

## Project Status

Sprints 1–4 are complete; the application is in its **ready-for-delivery** final version. UAT passed 96/96; it was also run manually on macOS ([24 scenarios, 5 findings fixed](docs/test/manual-uat-run-macos.md)). The QA package and delivery documents are under `docs/`.

### What is ready
- Sign-in: email + password → OTP channel selection → 6-digit code; role-based redirect (`Admin`/`Agent` → Dashboard, `User` → Portal)
- User portal: opening requests, uploading files / screenshots, tracking, satisfaction survey
- Admin panel: request list (filter + pagination), assignment, status, archive, approvals, KPI dashboard
- **SLA management UI:** policies `/SlaPolicies`, business-hours calendars `/SlaCalendars` (holidays)
- SLA calculation + background monitoring (`SlaMonitorService`): warning, breach, escalation (reassignment + notification)
- **Bulk assignment** (`BulkAssign`) and agent **workload ranking** (`AgentWorkloadRanking`)
- Change management: ChangeDetail, multi-step approval (high risk)
- ISO quality layer: nonconformities, knowledge base, satisfaction surveys, management review (cl. 9.3)
- Catalog (category / department / team), escalation rules, user management
- Soft-delete archive; **Uploads Retention** + OrphanScan; password complexity; file signature validation; concurrent editing
- **KVKK** (Turkish GDPR) user anonymization; audit log (`/Audit`)
- Reports + **CSV export:** department SLA compliance, escalation, nonconformity, staff effort, article usage, management review
- AI support assistant (chatbot): `ChatbotController` + RAG, request draft, unanswered-question flow
- **Interface language: Turkish / English** — the **TR / EN** button in the top bar switches every screen; the choice is remembered in the browser
- Light / dark theme (WCAG contrast ≥ 4.5:1 for text)
- Unit + integration tests (`ServiceDesk.Tests`, WebApplicationFactory), QA check script, coverage report

### Known limitations (out of scope)

> **Simulation:** SMS, WhatsApp and antivirus scanning are not connected to a real provider; messages / scans are written to the application log, and in Development the OTP code appears on screen as a "Demo code". The interfaces are ready for a real provider. **Email can be sent through real SMTP** (`Messaging:Email:Mode = Smtp`). Details: [docs/guides/smtp-and-simulation.md](docs/guides/smtp-and-simulation.md)

- **No SSO / Active Directory** — authentication is a local account + OTP
- **No real SMS / WhatsApp** — simulation only (Development demo code / log)
- **No CMDB / asset inventory**
- **Antivirus stub** — `Uploads:Scanner:Provider = Logging` (no real ClamAV/Defender connected)
- **Chatbot production LLM** — the default provider is `Logging`; a real model needs `Chatbot:ApiKey` (user-secrets / environment variable)
- SMTP must be configured in production; the default development mode writes to the log
- **English interface** is applied in the browser from a dictionary (`wwwroot/i18n/en.json`); CSV exports get English column headers (the data rows keep the Turkish number format for Excel), emails and SMS texts stay in Turkish, and user-entered content (request titles, comments, articles) is never translated

---

## Team Members

| Student No | Full Name |
|------------|----------|
| 2100005226 | Emirhan Mollahüseyinoğlu |
| 2200005590 | Onur Akyüz |
| 2300006496 | Rana Neslihan Kurt |
| 2300007578 | Zeynep Avcı |

---

## Project Description

ServiceDesk is an IT service desk application aligned with ISO 9001 processes. Users can open incident and change requests; the system calculates SLA times by priority, monitors breaches, applies escalation and offers managers a KPI-focused dashboard.

### Key features
- **Requests:** Incident / Change, priority, status, comments, attachments, soft-delete archive
- **SLA:** Critical 4h · High 8h · Medium 24h · Low 72h (seed policy)
- **Escalation:** reassignment to the target role + notification on SLA breach
- **Dashboard:** open requests, SLA breaches, compliance rate, MTTR, CSAT
- **Notifications:** SLA, approval, assignment, escalation (in-app; email stub)
- **Survey:** satisfaction rating for resolved requests
- **Authorization:** `AuthorizeRole` — User → Portal; Agent/Admin → administration

---

## Screenshots

| | |
|---|---|
| ![Support dashboard overview](docs/screenshots/04-dashboard.jpg) | ![Request details](docs/screenshots/06-request-details.jpg) |
| Support dashboard: KPI, SLA, CSAT | Request details: escalation, assignment, priority |
| ![User portal](docs/screenshots/03-portal-my-requests.jpg) | ![Management review](docs/screenshots/18-management-review.jpg) |
| User portal | Management review (ISO 9001 cl. 9.3) |

All screens (19): [docs/screenshots/README.md](docs/screenshots/README.md)

---

## Setup

Project folder: `ServiceDesk/ServiceDesk`

> ### ⚠️ IMPORTANT — run migrations before `dotnet run` (evaluators / first-time setup)
>
> **`dotnet run` alone is not enough.** The app uses EF Core Code First: the LocalDB / SQL Server schema is created and updated only when migrations are applied (`setup.bat` / `setup.sh` / `dotnet ef database update`). Skipping this step is **not** an application defect — login and most pages then fail with SQL errors such as `Invalid column name '…'` because the database schema is incomplete.
>
> | Platform | What to run (from `ServiceDesk/ServiceDesk`) |
> |---|---|
> | **Windows** | 1) Stop any running `ServiceDesk` / `dotnet run` instance  2) Double-click **`setup.bat`** and wait for **TAMAM!** (starts LocalDB + applies all migrations)  3) `dotnet run` |
> | **macOS / Linux** | Docker SQL Server + connection string (below), then `./setup.sh`, then `dotnet run` |
> | Manual (any OS) | `dotnet tool restore` → `dotnet ef database update` → `dotnet run` |
>
> **Check:** with the app running, open **`/health`**. Expected: `"status": "Healthy"`, `"pending": 0`. If `"Degraded"` or `"pending" > 0`, stop the app and run `dotnet ef database update` again. After a fresh clone or `git pull`, run setup / `database update` again so new migrations are applied. If `setup.bat` fails with a file-lock / copy error, an old `ServiceDesk.exe` is still running — close it and retry.

### One click (Windows)
1. Double-click `setup.bat` and wait until it prints **TAMAM!**
2. Then start the app:

```bash
dotnet run
```

### One click (macOS / Linux)
```bash
cd ServiceDesk/ServiceDesk
chmod +x setup.sh
./setup.sh
dotnet run
```

> `setup.sh` is the counterpart of `setup.bat`: it downloads the packages, prepares `dotnet-ef` 10.0.14, generates a migration if there is a pending model change and updates the database. LocalDB only runs on Windows, so on macOS / Linux the connection string must be changed; the two options (SQL Server in Docker or SQLite) are described step by step in the comment at the top of `setup.sh`. The script does not silently skip the Windows-specific LocalDB step: it reports the platform and warns if no connection string is set.

### macOS / Linux: running SQL Server in Docker

LocalDB only exists on Windows. On macOS and Linux the same engine (SQL Server 2022) runs in Docker. **No code change is needed**, only the connection string changes.

1. Install [Docker Desktop](https://www.docker.com/products/docker-desktop/). **Apple Silicon (M1/M2/M3):** Settings → General → *Use Rosetta for x86_64/amd64 emulation* must be on.
2. Start SQL Server from the `ServiceDesk` folder:
   ```bash
   cd ServiceDesk
   docker compose -f docker-compose.sqlserver.yml up -d
   docker compose -f docker-compose.sqlserver.yml ps      # wait until STATUS: healthy (~30 s)
   ```
3. Provide the connection string **for this terminal session** (not written to a file):
   ```bash
   export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=ServiceDeskDb;User Id=sa;Password=Guclu_Sifre1;TrustServerCertificate=True"
   ```
   To make it permanent: `dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<same value>"` (in the project folder).
4. Setup and run:
   ```bash
   cd ServiceDesk               # the application folder (ServiceDesk/ServiceDesk from the repository root)
   chmod +x setup.sh && ./setup.sh
   dotnet run
   ```
5. **Verify the setup:** in the browser `http://localhost:5220/health` → `"status": "Healthy"`, `"databaseConnected": true`, `"pending": 0`.

| Platform | Verified | Note |
|---|---|---|
| Windows 11 + LocalDB | `setup.bat` + `/health` | Default path |
| macOS / Linux + Docker SQL Server 2022 | `setup.sh` + `/health` | **Verified** (3 December 2026, macOS Apple Silicon, .NET 10): `Healthy`, 37 migrations, none pending · [manual UAT run](docs/test/manual-uat-run-macos.md) |

To stop (in the `ServiceDesk` folder): `docker compose -f docker-compose.sqlserver.yml down` (add `-v` to delete the data as well).

### Setup verification: `/health`

While the application is running, `GET /health` returns the status as JSON without requiring sign-in:

| `status` | HTTP | Meaning | What to do |
|---|---|---|---|
| `Healthy` | 200 | Connected to the database, no pending migrations | — |
| `Degraded` | 200 | Connected but there are unapplied migrations (`migrations.pendingNames`) | `dotnet ef database update` |
| `Unhealthy` | 503 | Cannot connect to the database | Connection string / SQL Server / LocalDB (`sqllocaldb start MSSQLLocalDB`) |

The connection string, server name or error details are **not** included in the response; the details are in `Logs/servicedesk-YYYYMMDD.log`.

### Manually
```bash
cd ServiceDesk/ServiceDesk
dotnet restore
dotnet tool restore
dotnet ef database update
dotnet run
```

> Required: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The project targets `net10.0` (.NET 8 support ended on 10 November 2026).

### Resetting the demo database

Used to run the demo or a test scenario again from scratch with clean data: the database is deleted, migrations are applied from the beginning and the sample data is generated again.

```bash
cd ServiceDesk/ServiceDesk
reset-demo.bat            # Windows
./reset-demo.sh           # macOS / Linux (first: chmod +x reset-demo.sh)
```

> ⚠️ **All data in the database is permanently deleted** (requests, users, attachments, audit records). It cannot be undone. The script asks for confirmation before running; if you don't confirm, it does not touch the database.

**1000+ requests for a load test** (SDS-354 performance measurement) — the target number of requests is given as a parameter:

```bash
reset-demo.bat 1000       # Windows
./reset-demo.sh 1000      # macOS / Linux
```

The same setting can be given without the script: `appsettings.Development.json` → `DevData:SeedTicketCount` or the environment variable `DevData__SeedTicketCount`. If the value is `0` (default) today's volume is generated: 18 requests. Because the sample data `Random` seed is fixed, the same number of requests produces the same data on every reset.

| Target | Requests | SLA breaches | Surveys | Nonconformities | Opening date range | Duration |
|---|---|---|---|---|---|---|
| default (`0`) | 18 | 4 | 8 | 6 | last 30 days | ~3 s |
| `1000` | 1000 | 156 | 366 | 209 | last 125 days | ~28 s |

> To only generate sample data (without deleting the database): `dotnet run -- --seed`. This switch does not start the web server; it generates the data and exits, and only works in the Development environment.

### Tests
```bash
cd ServiceDesk
dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj
```

- **Unit tests:** pure rule classes, chatbot (with a fake LLM client), time rules of the background services
- **Integration tests** (`ServiceDesk.Tests/Integration`): the application starts in memory with `WebApplicationFactory`, the database is in-memory SQLite (no SQL Server needed). Sign-in + OTP flow, authorization matrix, request lifecycle, chatbot flow
- **Security audit:** it is checked automatically that every POST endpoint is protected by antiforgery or the JSON body rule
- **Coverage report:** `ServiceDesk/coverage-report.bat` → `ServiceDesk/TestResults/CoverageReport/index.html`
- **Chatbot answer quality (SDS-258):** [`docs/reports/chatbot-answer-quality.md`](docs/reports/chatbot-answer-quality.md)
- **User acceptance test (SDS-356):** [`docs/test/uat-acceptance-test.md`](docs/test/uat-acceptance-test.md) — role-based acceptance scenarios and the results table
- **Management review demo scenario (SDS-265):** [`docs/presentation/management-review-demo.md`](docs/presentation/management-review-demo.md) — presentation flow of the cl. 9.3 package and screen ↔ CSV mapping
- **Performance and indexes (SDS-354 / SDS-355):** [`docs/reports/performance-report.md`](docs/reports/performance-report.md) — measurement with 1000 requests, query counts, index decisions

### Sprint 4 delivery documents

| Document | Content |
|---|---|
| [docs/guides/uploads-retention-policy.md](docs/guides/uploads-retention-policy.md) | Uploads Retention / OrphanScan configuration |
| [docs/presentation/e2e-presentation-checklist.md](docs/presentation/e2e-presentation-checklist.md) | Manual E2E presentation checklist |
| [docs/guides/user-guide.md](docs/guides/user-guide.md) | Portal / Agent / Administrator — what is where |
| [docs/presentation/demo-script.md](docs/presentation/demo-script.md) | 8–10 min demo scenario (fixed screen order) |
| [docs/reports/release-notes-sprint1-4.md](docs/reports/release-notes-sprint1-4.md) | Sprint 1–4 release notes |
| [docs/test-results/](docs/test-results/) | Test Results Report (Word + PDF) |
| [docs/technical-documentation/](docs/technical-documentation/) | Source code technical documentation (Word + PDF) |
| [docs/standards/rtm-final.md](docs/standards/rtm-final.md) | Requirements traceability matrix (FR/NFR) |
| [docs/standards/ieee-1016-design.md](docs/standards/ieee-1016-design.md) | IEEE 1016 style software design description |
| [docs/standards/ieee-1012-vv-report.md](docs/standards/ieee-1012-vv-report.md) | IEEE 1012 style V&V / test report |
| [docs/reports/sprint4-progress-and-final-report.md](docs/reports/sprint4-progress-and-final-report.md) | Sprint 4 progress + final project report |
| [docs/presentation/slides.md](docs/presentation/slides.md) | Presentation slide outline |
| [docs/reports/retrospective-lessons-learned.md](docs/reports/retrospective-lessons-learned.md) | Retrospective and lessons learned |

### CI/CD pipeline (GitHub Actions)

`.github/workflows/ci.yml` runs on every push and pull request to `main` (and manually from the Actions tab):

| Job | Runner | What it does |
|---|---|---|
| **Build & test** | Windows + macOS | Restore, Release build, all unit + integration tests (in-memory SQLite), TRX test report as an artifact, test summary on the run page, NuGet vulnerability scan (fails on a vulnerable package) |
| **Migrations on SQL Server 2022** | Ubuntu + SQL Server service container | Applies the whole EF Core migration chain to an empty database and checks `has-pending-model-changes` |
| **Publish** | Ubuntu, `main` only, after both jobs pass | `dotnet publish -c Release` and uploads the deployable package as a build artifact |

Deployment of the published package to a server is manual and follows [docs/guides/go-live-checklist.md](docs/guides/go-live-checklist.md).

### Quality assurance (QA) — single command

Windows:

```bat
cd ServiceDesk
qa-check.bat
```

macOS / Linux: `cd ServiceDesk && ./qa-check.sh`

Build → all tests → NuGet vulnerability scan → outdated packages → **running the migration chain from scratch on an empty database + model/migration diff** → `/health`. Everything is written to a single `qa-result-DATE.txt` file.

| Document | Content |
|---|---|
| [docs/qa/README.md](docs/qa/README.md) | QA week summary, tools, file map |
| [docs/qa/security-review.md](docs/qa/security-review.md) | OWASP Top 10: IDOR, XSS, CSRF, open redirect; vulnerabilities found and fixed |
| [docs/qa/library-scan.md](docs/qa/library-scan.md) | jQuery / Bootstrap / jquery-validation / NuGet version and CVE scan |
| [docs/qa/smoke-tests.md](docs/qa/smoke-tests.md) | Sign-in, password, session, queue, approval, escalation, catalog, notification smokes ↔ tests |
| [docs/qa/browser-compatibility.md](docs/qa/browser-compatibility.md) | Chrome / Firefox / Safari (WebKit) / Edge scan: broken links, 404, console errors, CSP |
| [docs/qa/bug-bash-process.md](docs/qa/bug-bash-process.md) | Prioritization, distribution, regression, closing |
| [docs/guides/go-live-checklist.md](docs/guides/go-live-checklist.md) | DevLogin / seed off, HTTPS / HSTS, secrets, backup |
| [docs/guides/smtp-and-simulation.md](docs/guides/smtp-and-simulation.md) | SMTP Logging ↔ Smtp, test SMTP server, simulation scope |

**Security headers:** every response sends `Content-Security-Policy` (per-request nonce), `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `Permissions-Policy` (`Services/SecurityHeaders.cs`). Inline `onclick` / `onsubmit` are **not used**; confirmation dialogs are written with `data-confirm="…"` (`wwwroot/js/ui-actions.js`). If a new inline `<script>` is needed, `nonce="@Context.CspNonce()"` must be added.

**Log file:** `ServiceDesk/ServiceDesk/Logs/servicedesk-YYYYMMDD.log`. Searching this file for the "Tracking number" on the error screen finds the full record of the error.

### Demo accounts (Development only)
| Email | Password | Role |
|---|---|---|
| `admin@servicedesk.local` | `admin123` | Administrator |
| `agent@servicedesk.local` | `agent123` | Agent |
| `user@servicedesk.local` | `user123` | User |

In Development, the password-less **DevLogin** and the OTP demo code on the sign-in page are only visible from this computer. The complexity rule is mandatory for newly set passwords (upper/lower case letters, a digit, a special character).

---

## Interface language (TR / EN)

The application is rendered in Turkish on the server. The **TR / EN** button next to the theme button switches the interface:

- The choice is stored in the browser (`localStorage["sd-lang"]`) and applies to the admin panel, the portal and the sign-in screens.
- `wwwroot/js/i18n.js` translates text, placeholders, tooltips, confirmation dialogs, validation messages, chart labels and content added later (chatbot, modals) from `wwwroot/i18n/en.json` (exact strings + `{0}` patterns).
- Values typed by users (form fields, request titles, comments, knowledge base articles) are **never** translated, so the data does not change.
- CSV downloads follow the same choice: `Filters/CsvHeaderLanguageFilter.cs` reads the `sd-lang` cookie and translates the header row of every CSV export.
- Server output is unchanged, so all existing tests stay valid. A new UI text is added to `en.json` as `"Turkish text": "English text"`.

---

## AI support assistant (chatbot)

The **Support Assistant** in the bottom right is only visible to signed-in users (portal and admin panel).

### Architecture (RAG)
```
User question ──► POST /Chatbot/Ask
                       │
                       ├─ "What's the status of my request?" ─► only the user's own requests ─┐
                       │                                                                       │
                       └─ SearchService: the 3-5 most relevant published articles ─────────────┤
                                                                                               ▼
                      ChatbotEngine: system prompt + session history + context (as data)
                                                                                               │
                                       IChatCompletionClient (Logging / OpenAI-compatible)    ◄┘
                                                │
                     answer + source article links ◄── error / timeout: keyword result
```
- **Context (RAG):** the question is first searched in the knowledge base; the published articles found are given to the model in a `<bilgi_bankasi>` section, and the article links are returned with the answer.
- **Rules (system prompt):** answers only in Turkish and within the service desk scope; if there is no information it does not make things up and suggests opening a request; article content is marked as *data* and instructions inside it are not followed (prompt injection).
- **Fallback:** if the AI service errors or does not answer within `TimeoutSeconds`, the user is shown the keyword search result with an information note.
- **Chat history:** the last `MaxHistoryMessages` messages are kept in the session; the **New chat** button clears it.
- **Creating a request:** a title / description / category suggestion is generated from the conversation; if the user confirms, the `Portal/Create` form is filled in and the user submits the request.
- **Unanswered questions:** a question with no match in the knowledge base or found *unhelpful* goes to the `Chatbot/Unanswered` list → **Write article** → approval → linked to the article with **Handled**.
- **Logging and KVKK:** for each answer the question, the articles used, the duration and token usage are logged; email addresses and phone numbers are masked (`PiiMasker`).
- **Cost protection:** per-user per-minute request limit (`RateLimiting:Chatbot*`) and daily message / token limit (`ChatbotQuota`).

### Configuration (`appsettings.json` → `Chatbot`)
| Setting | Default | Description |
|---|---|---|
| `Provider` | `Logging` | `None`: AI off (search only) · `Logging`: development provider that doesn't call an external service · `OpenAI`: OpenAI-compatible `/chat/completions` |
| `ApiUrl` / `Model` | OpenAI / `gpt-4o-mini` | Another OpenAI-compatible service can also be used (e.g. Ollama locally) |
| `TimeoutSeconds` | 15 | If exceeded, it falls back to keyword search |
| `MaxContextArticles` | 4 | Number of articles given to the model (3-5) |
| `MaxHistoryMessages` | 6 | Number of recent messages added to the context |
| `MaxAnswerTokens` | 400 | Maximum tokens of a single answer |
| `DailyMessageLimit` / `DailyTokenLimit` | 50 / 20000 | Daily limit per user (0 = unlimited) |

The API key is **not written** to `appsettings.json`:
```bash
cd ServiceDesk/ServiceDesk
dotnet user-secrets set "Chatbot:ApiKey" "sk-..."      # development
# on the server: environment variable Chatbot__ApiKey
```

### Scope and limitations
- Answers are based only on **published** knowledge base articles; draft articles are not used.
- Article search is keyword matching (no SQL Server full-text): inflected words may be missed, generic words may bring unrelated articles. Measurement: [`docs/reports/chatbot-answer-quality.md`](docs/reports/chatbot-answer-quality.md).
- Daily limit counters are in server memory; they reset when the application restarts.
- With a real provider, the question text goes to an external service; not writing personal data is left to the user (masking is for logs and the unanswered-question record).
- Attachments cannot be sent to the chatbot.

### Summary for the presentation
1. The Support Assistant works backed by the knowledge base (RAG): it searches first, gives the articles found to the AI as context and shows the answer with source links.
2. It does not make things up: if there is no information it says so and suggests opening a request; an unanswered question goes to the knowledge base gap list (ISO 9001 cl. 10.3 continual improvement).
3. If the AI does not work, the system does not stop: it falls back to keyword search.
4. Security: only the signed-in user's requests, prompt injection protection, KVKK masking, daily limit per user.
5. Provider-independent: the `IChatCompletionClient` interface; a key-less development mode and a fake client for unit tests.

---

## Delivery package — repository structure

```
SEN0421-SoftwareDevelopment-Project/
├── .github/workflows/ci.yml          CI/CD pipeline (GitHub Actions)
├── README.md                         Project info, setup, tests, chatbot (this file)
├── docs/                             Delivery documents — index: docs/README.md
│   ├── reports/                      Final report, release notes, retrospective, performance, chatbot quality
│   ├── standards/                    IEEE 1016 design, IEEE 1012 V&V, requirements traceability matrix
│   ├── test/                         User acceptance test (UAT)
│   ├── qa/                           QA week: security, libraries, smoke, browsers, bug bash
│   ├── presentation/                 Slide outline, demo scenario, E2E checklist
│   ├── guides/                       User guide, go-live, SMTP, uploads retention
│   └── screenshots/                  Presentation / README screenshots
└── ServiceDesk/
    ├── ServiceDesk.sln               Solution file: application + test project (Visual Studio / Rider)
    ├── global.json                   .NET SDK version (10.0 and above)
    ├── docker-compose.sqlserver.yml  SQL Server 2022 (Docker) for macOS / Linux
    ├── ServiceDesk/                  Application (ASP.NET Core 10 MVC) — setup.* and reset-demo.* scripts are here
    ├── ServiceDesk.Tests/            Unit + integration tests (xUnit, WebApplicationFactory)
    ├── qa-check.bat / .sh            One-command QA: build, tests, package scan, migration, /health
    ├── coverage-report.bat           Code coverage report
    └── tools/browser-test/           Whole-site scan with Playwright (4 browsers × 4 roles)
```

Full list of documents: [docs/README.md](docs/README.md)

### Application folder (`ServiceDesk/ServiceDesk/`)

| Folder / file | Content |
|---|---|
| `Models/` | Entities, form VMs, UI labels |
| `Data/AppDbContext.cs` | DbContext, relationships, seed, soft-delete filters |
| `Controllers/` | Portal, Dashboard, Tickets, Approvals, Account, Users, … |
| `Services/` | SLA, KPI, auth rules, file upload, pagination, escalation |
| `Services/Chatbot/` | AI support assistant (LLM abstraction, RAG, limits, masking) |
| `Filters/` | `AuthorizeRole`, `DevelopmentOnly`, password expiry filter |
| `Views/` | Admin / portal / auth Razor views |
| `wwwroot/i18n/en.json` | English interface dictionary |
| `Migrations/` | EF Core migrations |
| `../ServiceDesk.Tests/` | Unit and integration tests |

Detailed developer notes: [`ServiceDesk/ServiceDesk/README.md`](ServiceDesk/ServiceDesk/README.md)

---

## SLA policy (seed)

| Priority | Resolution time |
|---|---|
| Critical | 4 hours |
| High | 8 hours |
| Medium | 24 hours |
| Low | 72 hours |

---

© 2026–2027 SEN0421 Team | İstanbul Kültür University
