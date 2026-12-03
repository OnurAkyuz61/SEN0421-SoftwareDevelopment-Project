# Software design description (IEEE 1016 style) — ServiceDesk

**System:** ISO 9001 IT Service Desk (SDS-07)  
**Technology:** ASP.NET Core 10 MVC (.NET 10 LTS) · EF Core · SQL Server · Bootstrap 5  
**Version:** Sprint 1–4 final

---

## 1. Purpose and scope

Users open incident/change requests; agents handle assignment, SLA and resolution; the administrator follows the ISO 9001 quality cycle through the catalog, policies, reports and audit.

## 2. Architectural views

### 2.1 Context

```
[End user] ──► Portal MVC
[Agent/Administrator] ──► Admin panel MVC
         │
         ▼
   ASP.NET Core 10 ──► SQL Server
         │
   BackgroundService: SLA · Retention · Orphan · Digest · Message queue
         │
   External: SMTP (optional) · LLM API (optional) · SMS/WhatsApp (simulation)
```

### 2.2 Layers

| Layer | Responsibility |
|---|---|
| `Views/` | Razor UI (Portal / Panel / Auth layout) |
| `Controllers/` | HTTP, authorization, VM binding |
| `Services/` | Business rules, SLA, upload, chatbot, reports |
| `Data/` | `AppDbContext`, seed, migrations |
| `Models/` | Entity + form VM |
| `Filters/` | Role / DevelopmentOnly |
| `wwwroot/js/i18n.js` + `wwwroot/i18n/en.json` | English interface (client-side translation, TR / EN switch) |

### 2.3 Module relationships (summary)

```mermaid
flowchart LR
  Portal --> Tickets
  Tickets --> SLA[SlaCalculator / Monitor]
  Tickets --> NC[Nonconformities]
  Tickets --> Survey
  Tickets --> Attach[FileStorage / Retention]
  Knowledge --> Chatbot
  Chatbot --> Knowledge
  Reports --> KPI[Dashboard KPI]
  Reports --> NC
  Auth[Account OTP] --> Portal
  Auth --> Dashboard
  Admin[Users Catalog SLA UI Audit] --> Tickets
```

## 3. Data model (ER — summary)

```mermaid
erDiagram
  AppUser ||--o{ Ticket : requester
  AppUser ||--o{ Ticket : assignee
  Ticket ||--o{ Attachment : has
  Ticket ||--o{ TicketComment : has
  Ticket ||--o{ TicketHistory : has
  Ticket }o--|| SlaPolicy : uses
  SlaPolicy }o--o| BusinessCalendar : calendar
  Ticket ||--o| SurveyResponse : csat
  Ticket ||--o{ Nonconformity : may_raise
  Nonconformity ||--o{ NonconformityAttachment : evidence
  Category ||--o{ Ticket : classifies
  Department ||--o{ AppUser : belongs
  Team ||--o{ AppUser : members
  KnowledgeArticle ||--o{ KnowledgeArticleRevision : versions
  AppUser ||--o{ AuditLog : actor
  EscalationRule }o--|| SlaPolicy : triggers_on
```

## 4. Key design decisions

| Decision | Rationale |
|---|---|
| Soft-delete requests/attachments | Wrong deletions + audit trail; disposal through Retention |
| SLA with business-hours calendars | Business time (not 24×7) gives realistic breaches |
| RAG chatbot | Less fabrication; ISO continual improvement (unanswered question → article) |
| Stub messaging / AV | Course scope; the interface is ready for a real provider |
| Cookie session + OTP | An extra verification layer while there is no SSO |
| Client-side English dictionary | The server and its 1263 tests stay unchanged; user data is never translated |

## 5. Security design

- Authorization: controller/action `[AuthorizeRole]`
- CSRF: antiforgery (forms) / JSON body rules
- Headers: CSP nonce, X-Frame-Options DENY, nosniff
- Upload: extension + content signature; quota; scanner abstraction
- KVKK: anonymization, PII masking (chatbot log)

## 6. Deployment view

Development: LocalDB (Windows) or Docker SQL Server (macOS/Linux). Production: `appsettings.Production.json`, DevLogin/seed off, HTTPS/HSTS — `docs/kilavuzlar/canliya-cikis-kontrol-listesi.en.md`.
