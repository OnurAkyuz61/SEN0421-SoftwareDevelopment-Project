# User guide (1 page)

ServiceDesk — an ISO 9001 focused IT service desk. Sign-in: email + password → OTP (6-digit code).

| Role | Typical page after sign-in |
|---|---|
| **User** | `/Portal` |
| **Agent** | `/Dashboard` |
| **Administrator (Admin)** | `/Dashboard` (+ administration menus) |

**Language:** the **TR / EN** button next to the theme button in the top bar switches the interface between Turkish and English; the choice is remembered in the browser.

---

## Portal (end user)

| What | Where |
|---|---|
| My requests, filter, tracking | `/Portal` |
| New request + file / screenshot | `/Portal/Create` |
| Knowledge base (published articles) | `/Knowledge` |
| Satisfaction survey | From the resolved request's details |
| Profile, notifications | `/Profile`, `/Notifications` |
| Support assistant (chatbot) | Bottom-right button |

Tip: the assistant suggests articles or produces a request draft; you submit the request yourself.

---

## Agent dashboard

| What | Where |
|---|---|
| KPI summary | `/Dashboard` |
| Request queue, filter, pagination, CSV | `/Tickets` |
| Assignment (workload ranking), status, comment | Request details / assignment screen |
| Bulk assignment | List selection → BulkAssign |
| Archive (soft delete) | `/Tickets/Archived` |
| Change approvals | `/Approvals` |
| Survey results | `/Surveys` |
| Nonconformities | `/Nonconformities` |
| Writing knowledge base articles / unanswered chatbot questions | `/Knowledge`, `/Chatbot/Unanswered` |
| Reports (department SLA, escalation, effort, cl. 9.3) | `/Reports/...` |

Internal notes are only visible in the panel; they never leak to the portal.

---

## Administrator (Admin)

In addition to the agent permissions:

| What | Where |
|---|---|
| User CRUD, invitation, CSV import | `/Users` |
| KVKK anonymization | User list / edit → Anonymize |
| SLA policies (versioned) | `/SlaPolicies` |
| Business-hours calendars / holidays | `/SlaCalendars` |
| Escalation rules | `/EscalationRules` |
| Catalog (category / department / team) | `/Catalog` |
| Notification queue | `/MessageQueue` |
| Audit log | `/Audit` |

---

## Common

- Session: warning after ~30 min without activity; absolute upper limit 8 hours (`Auth` settings).
- Password: at least 8 characters + upper/lower case + a digit + a special character.
- Support: the Development demo accounts are in the root `README.en.md`.
