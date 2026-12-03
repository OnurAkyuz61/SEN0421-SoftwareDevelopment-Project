# End-to-end presentation checklist (manual E2E)

Before the presentation, reset the demo data, start the application, then tick the boxes in order.

```bash
cd ServiceDesk/ServiceDesk
./demo-sifirla.sh          # Windows: demo-sifirla.bat
dotnet run
```

| Role | Account | Password |
|---|---|---|
| User | `user@servicedesk.local` | `user123` |
| Agent | `agent@servicedesk.local` | `agent123` |
| Administrator | `admin@servicedesk.local` | `admin123` |

> To present in English, press **TR / EN** in the top bar once; the choice is remembered for every screen.

---

## 1. Sign-in + OTP

- [ ] `/Account/Login` → user email/password
- [ ] OTP channel selection (SMS / WhatsApp / Email)
- [ ] In Development the demo code appears on screen; the code is verified
- [ ] User → `/Portal`; Agent/Admin → `/Dashboard`

## 2. Portal — request + attachment

- [ ] Portal → **New request** (`/Portal/Create`)
- [ ] Incident is selected; category / priority / description are filled in
- [ ] A file or screenshot is attached (extension + size rule passes)
- [ ] It appears in the request list; the attachment can be downloaded in the details

## 3. Agent — assignment / resolution

- [ ] Sign in as agent; the new request is in the `/Tickets` queue
- [ ] Assignment screen: workload ranking is visible; assign to yourself or another agent
- [ ] (Optional) Bulk selection + **BulkAssign**
- [ ] Status: In progress → Resolved; a resolution note is written
- [ ] The internal note does not leak to the portal

## 4. Survey

- [ ] User: satisfaction survey link on the resolved request
- [ ] The survey is filled in; Admin/Agent → the result is visible in `/Surveys`

## 5. Dashboard KPI

- [ ] `/Dashboard`: open requests, SLA breaches, compliance %, MTTR, CSAT
- [ ] Charts are filled with seed data (if needed `demo-sifirla` + volume)

## 6. SLA / nonconformity (NC)

- [ ] Admin: `/SlaPolicies` policy list; `/SlaCalendars` business-hours calendar
- [ ] Breached request or seed NC record → `/Nonconformities`
- [ ] NC details / closing evidence (if any) are shown

## 7. Reports

- [ ] `/Reports/SlaByDepartment` (+ CSV)
- [ ] `/Reports/Escalations`, `/Reports/Nonconformities`
- [ ] `/Reports/ManagementReview` (cl. 9.3) + CSV / print

## 8. Audit

- [ ] `/Audit` critical actions (sign-in, assignment, anonymization, attachment purge etc.)
- [ ] Filter / pagination work

## After the presentation

- [ ] Signed out of the demo accounts
- [ ] Reminded that DevLogin is off in production (see `docs/kilavuzlar/canliya-cikis-kontrol-listesi.en.md`)
