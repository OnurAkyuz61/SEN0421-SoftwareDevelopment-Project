# Presentation scenario (8–10 min)

Fixed screen order. First: `demo-sifirla` (demo reset) + `dotnet run`. Accounts: user → agent → admin (or DevLogin). To present in English, switch the interface with the **TR / EN** button once; the choice is kept.

| Min | Screen | What to show / say |
|---|---|---|
| 0:00–0:45 | `/Account/Login` | Problem: scattered IT requests, no SLA tracking. Solution: a service desk with ISO 9001 processes. Email+password → OTP channel → demo code. |
| 0:45–2:00 | `/Portal` → Create | User: open an incident, category/priority, **upload an attachment**. "The end user opens a request + evidence from one place." |
| 2:00–3:30 | `/Tickets` → assignment | Agent: queue, filter. **Workload ranking** on assignment; optional bulk assignment. Set the status to resolved. |
| 3:30–4:15 | Portal survey + `/Surveys` | The user fills in the survey; CSAT as a quality input (cl. 9.1). |
| 4:15–5:15 | `/Dashboard` | KPI: open requests, SLA breaches, compliance, MTTR, CSAT. "Management at a glance." |
| 5:15–6:30 | `/SlaPolicies` → `/SlaCalendars` → NC | Policy + business-hours calendar. `/Nonconformities`: breach → nonconformity (cl. 10.2). |
| 6:30–8:00 | `/Reports/ManagementReview` | cl. 9.3 package: indicators, NC, survey, knowledge base, storage. **Download CSV**. (Details: `yonetim-gozden-gecirme-demo.en.md`) |
| 8:00–9:00 | Chatbot + `/Audit` | RAG assistant (article source). Audit: who did what. KVKK anonymization briefly (`/Users`). |
| 9:00–10:00 | Closing | Limitations: no SSO/AD; SMS/WhatsApp simulation; antivirus stub; chatbot needs an API key in production. Go-live checklist + test/UAT reference. |

## Preparation check

- [ ] Seed data present (if needed `demo-sifirla.sh 300`)
- [ ] Demo OTP visible on screen (Development)
- [ ] At least one SLA breach / NC in the seed
- [ ] Chatbot answers in Logging mode

## Alternative short version (6 min)

Login OTP → Portal create+attachment → Agent assign/resolve → Dashboard → ManagementReview CSV → limitations.
