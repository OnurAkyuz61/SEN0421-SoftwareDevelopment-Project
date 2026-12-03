# Presentation slide outline — ServiceDesk (SDS-07)

Short texts; one idea per slide. Demo flow: `docs/sunum/sunum-senaryosu.en.md`.

---

### 1. Cover
**ServiceDesk** — ISO 9001 focused IT Service Desk  
SEN0421 · İstanbul Kültür University · Sprint 1–4 final

### 2. Problem
- Requests are scattered; SLA and escalation are not tracked  
- No satisfaction / nonconformity measurement  
- No single periodic quality package for management  

### 3. Solution
One application: portal + agent dashboard + administrator  
Incident/Change · SLA · NC · survey · report · audit

### 4. ISO 9001 mapping
| Clause | Screen / feature |
|---|---|
| 8.x Service | Request lifecycle |
| 9.1 | KPI + CSAT |
| 9.3 | Management review |
| 10.2 | Nonconformity |
| 10.3 | KB + chatbot unanswered questions |
| 7.5.3 | Retention / audit |

### 5. Architecture
.NET 10 LTS · ASP.NET Core MVC · EF Core · SQL Server  
Layers: Views → Controllers → Services → Data  
Background: SLA monitor, Retention, message queue  
Optional: SMTP, OpenAI-compatible LLM  
Interface: Turkish / English (TR / EN switch), light / dark theme

### 6. Roles
User → Portal · Agent → queue/assignment · Admin → policy/catalog/audit

### 7. Demo flow (fixed order)
Login OTP → Portal request+attachment → Agent assign/resolve → Survey → Dashboard → SLA/NC → ManagementReview CSV → Audit

### 8. Sprint 4 highlights
SLA UI · business-hours calendars · bulk assignment · workload · department SLA report · KVKK anonymization · Retention · chatbot

### 9. Quality evidence
UAT 96/96 · automated test suite · QA week · `/health` · go-live checklist

### 10. Effort
Sheets Task Manager (BA effort tracking) · General Assessment tab  
4 sprints: skeleton → security/SLA → ISO+AI → operations/delivery  
368 tasks · 707 hours · all Done · 94.6% on time (all delays in Sprint 1)  
174–180 hours per person (each member ≈ 25%)

### 11. Limitations
No SSO/AD · SMS/WhatsApp simulation · no CMDB · AV stub · LLM API key needed in production

### 12. Closing / questions
Ready for delivery · documents in `docs/` · repo README
