# Release notes — Sprint 1–4

Project: **ServiceDesk (SDS-07)** · ASP.NET Core 10 MVC (.NET 10 LTS) · ISO 9001 IT service desk  
Status: **Sprints 1–4 completed · ready for delivery**

---

## Sprint 1 — Basic skeleton

- ASP.NET Core 8 MVC + EF Core Code First + LocalDB
- Sign-in (email/password), roles (User / Agent / Admin)
- Portal request creation; admin request list / details
- Seed SLA policies (Critical 4h … Low 72h)
- Basic entity model: Ticket, AppUser, Attachment, SlaPolicy

## Sprint 2 — Security, SLA, process

- OTP (SMS/WhatsApp/email channels; simulation + demo code)
- Role-based `AuthorizeRole`; soft-delete archive
- SLA calculation + `SlaMonitorService` (warning, breach, escalation)
- Change management + multi-step approval
- Catalog (category / department / team); notifications
- Password complexity, file signature validation, concurrent editing (`RowVersion`)
- Pagination, profile, password reset

## Sprint 3 — ISO quality + AI + reporting

- Nonconformity (NC) lifecycle, automatic NC (SLA / low CSAT)
- Knowledge base (publishing, versions, feedback)
- Satisfaction surveys + CSAT KPI
- Chatbot RAG (`ChatbotController`, Logging / OpenAI-compatible client)
- Management review report (cl. 9.3) + CSV
- Unit/integration tests, WebApplicationFactory

## Sprint 4 — Operations, compliance, delivery

- SLA management UI: `/SlaPolicies`, `/SlaCalendars` (business hours / holidays)
- Bulk assignment (`BulkAssign`), workload ranking (`AgentWorkloadRanking`)
- Department SLA compliance report; staff effort; article usage reports
- Uploads Retention + OrphanScan (`AttachmentRetentionService`)
- KVKK user anonymization; CSV exports (formula injection protection)
- Security headers (CSP, XFO, nosniff…); QA week; UAT 96/96
- .NET 8 → **.NET 10 (LTS)** migration (.NET 8 support ended on 10 November 2026); EF Core / ASP.NET Core packages 10.0.14
- macOS/Linux Docker SQL Server path; `/health`; go-live checklist
- Final delivery documents (Sprint 4 packages under `docs/`), each with an English `.en.md` version
- Turkish / English interface switch (TR / EN) and dark-theme contrast fixes

---

## Known limitations (unchanged)

- No SSO / Active Directory
- No real SMS / WhatsApp provider (simulation)
- No CMDB / asset inventory
- Antivirus scanner stub (`Uploads:Scanner:Provider = Logging`)
- `Chatbot:ApiKey` needed for a production LLM

## Verification

```bash
cd ServiceDesk && ./qa-kontrol.sh    # or qa-kontrol.bat
dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj
```

UAT: `docs/test/uat-kabul-testi.en.md` · QA: `docs/qa/README.en.md`
