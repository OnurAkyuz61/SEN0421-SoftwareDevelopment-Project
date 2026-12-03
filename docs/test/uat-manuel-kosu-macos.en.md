# Manual user acceptance test — macOS run

**Language:** English · [Türkçe](uat-manuel-kosu-macos.md)

**Date:** 3 December 2026 · **Version:** `main` (.NET 10) · **Environment:** macOS (Apple Silicon), .NET SDK 10.0.401, SQL Server 2022 (Docker, `docker-compose.sqlserver.yml`), Development, Chrome
**Scope:** running the scenarios in [uat-kabul-testi.en.md](uat-kabul-testi.en.md) manually on the real application through the User → Agent → Administrator chain. The 96 scenarios in the automated suite were also run with `dotnet test`: 1263 tests, 1258 passed, 0 failed, 5 skipped (only the SQL Server performance measurements that run with `SERVICEDESK_PERF=1`).

> The application was used in its default Turkish interface; the quoted screen messages are given in English translation.

## Setup verification

| Step | Result |
|---|---|
| `docker compose -f docker-compose.sqlserver.yml up -d` | The SQL Server 2022 container came up |
| `./kurulum.sh` | Model up to date, no new migration needed; 34 migrations applied to the empty database |
| `dotnet run --launch-profile http` | Development; sample data generated (18 requests) |
| `GET /health` | `Healthy`, `databaseConnected: true`, `pending: 0` |

## Scenarios

| # | UAT | Role | Step | Expected | Actual result | Status |
|---|---|---|---|---|---|---|
| 1 | G-01 | User | `user@servicedesk.local` + password → Continue | Channel selection screen, session not open yet | `/Account/OtpChannel` opened, phone masked (`0532 *** ** 33`) | Passed |
| 2 | G-02 | User, Agent | SMS → Send code → code | Redirect by role | User → `/Portal`, Agent → `/Dashboard`. In Development the demo code is filled in automatically (local requests only) | Passed |
| 3 | P-02 | User | Submit the new request form empty | No record is created, Turkish required-field messages | No record was created; messages in Turkish. The field label was "Konu" (Subject) but the message said "Başlık alanı zorunludur" (Title is required) → **B-04** | Passed (after the fix) |
| 4 | P-01 | User | Subject, category (Hardware), description + JPG attachment → Submit | A request number is given, the attachment is saved, the SLA target is calculated | `INC-2026-00019`; 54 KB attachment saved; resolution target 08.12.2026 15:00 (Medium = 24 business hours; opened Thursday 21:05 → Tuesday 15:00, business hours 09–18) | Passed |
| 5 | D-01 | Agent | Request details → I'll take it | The request is assigned to the staff member and written to history | "You took over the request."; history: Unassigned → Ayşe Destek; the button disappeared | Passed |
| 6 | D-07 | Agent | Reply to the user + 45 min time spent | The reply goes into the conversation, effort is added up | "Your reply was added to the request."; total effort 45 min (0.8 hours) | Passed |
| 7 | D-07 / D-08 | Agent → User | Write an internal note; look from the user portal | The internal note is not visible to the user | The internal note is marked on the agent screen; not in the portal. In the portal a "45 min" effort label appeared next to the reply → **B-02** | Passed (after the fix) |
| 8 | D-05 | Agent | Start processing → Resolved without a resolution code | Not saved, Turkish message | "Select a resolution code to close the request."; status stayed In progress | Passed |
| 9 | D-06 | Agent | Permanent fix + root cause → Resolved | The request is resolved, `ResolvedAt` is filled, the survey opens | "Resolved"; resolved at 03.12.2026 21:06; survey invitation in the portal (until 17.12.2026) | Passed |
| 10 | K-12 / K-13 | User | Fill in the survey with the lowest score | The response is saved; a low score opens a quality record | "Your rating was received. Your dissatisfaction was opened as a quality record"; open nonconformities 12 → 13 | Passed |
| 11 | Z-02 | User | Type `/Dashboard` and `/Tickets/Details/5` manually | The admin screen does not open, Turkish warning | Redirected to the portal: "You are not allowed to access this page." | Passed |
| 12 | P-13 | User | `/Portal/Details/9999` | Record not found screen | "Record not found" page | Passed |
| 13 | A (chatbot) | User | Support Assistant: "VPN bağlantım sürekli kopuyor" (my VPN keeps dropping) | Answer from the knowledge base + article link | Answer linked to the "VPN connection problems" article; development mode note | Passed |
| 14 | Y (SLA) | Administrator | `/SlaPolicies` | Policy list, version number | Times match the seed (Critical 4 h · High 8 h · Medium 1 day · Low 3 days). The version column printed the text `v@p.Version` → **B-01** | Passed (after the fix) |
| 15 | Y (calendar) | Administrator | `/SlaCalendars` | Business-hours calendar and holidays | Default Business Hours 09:00–18:00, Mon–Fri, 7 holidays | Passed |
| 16 | R (department) | Administrator | `/Reports/SlaByDepartment` | Compliance by department | 19 requests, 12 breaches, 36.8% compliance; first response 100.0% | Passed |
| 17 | R (9.3) | Administrator | `/Reports/ManagementReview` | Period indicators and comparison | Default period 01.10–03.12.2026; missing snapshot days are flagged on screen | Passed |
| 18 | R-01 | Administrator | Requests → CSV / Excel | Same set as the screen, Excel compatible | 19 records on screen = 19 rows in the CSV; UTF-8 BOM, `;` separator, 13 columns | Passed |
| 19 | Y-20 | Administrator | Users → Force sign-out → `/Audit` | The action goes into the audit log | "Forced sign-out · Administrator forced sign-out: Mehmet Kullanıcı (#3), 0 sessions closed" | Passed |
| 20 | D-15 | Administrator | `/Approvals` | Pending changes, rules explanation | 4 pending requests; "cannot be approved" warning for those whose window has passed. The info box was white in the dark theme → **B-03** | Passed (after the fix) |
| 21 | K (knowledge base) | Administrator | `/Knowledge` | Published articles, usage counts | 4 articles, with category and usage count | Passed |
| 22 | Y (users) | Administrator | `/Users` | User list, recent sign-in attempts | 3 users; last sign-ins and sign-in attempts are listed | Passed |
| 23 | Theme | Administrator | Dark theme → notification bell and user menu | All text readable (contrast ≥ 4.5:1) | Notification titles and the user name were almost black on the dark background (1.05:1) → **B-05**. After the fix, 35 pages + open menus + the chat window were measured automatically: no text below the threshold | Passed (after the fix) |
| 24 | Language | All | Top bar → **TR / EN** → sign-in, panel, portal, reports | The interface switches to English, user data does not change | Sign-in screen, menus, KPI cards, chart labels, form hints and validation messages in English; request titles / comments / article bodies unchanged. In a crawl of 46 pages in English mode, the only remaining Turkish text is user data | Passed |

**Summary:** 24 scenarios run · 24 passed (5 after the bug found was fixed) · 0 failed. The fixes were checked again on the same screens after the application was rebuilt and restarted: the SLA version shows `v1`, the info box follows the dark theme, there is no effort label in the portal, the empty form shows "Subject is required.", and the dark-theme menus are readable.

## Findings

| No | Screen | Finding | Fix | Regression test |
|---|---|---|---|---|
| B-01 | SLA policies (list, version history, edit) | The version column showed the text `v@p.Version` instead of the number. Razor treats `v@p` as an email address | `v@(p.Version)` | `SlaPolicyScreenTests` |
| B-02 | Portal request details | The time spent entered by agents ("45 min") was visible to the requester; effort is an internal work record | `_CommentThread`: label only for agents / administrators | `PortalEforGizlilikTests` |
| B-03 | Approvals, approval chain rules, message queue, request details | The `alert-light` info box stayed white in the dark theme | `theme.css`: `.alert-light` bound to the theme | — (visual) |
| B-04 | New request form | Label "Konu" (Subject), validation message "Başlık alanı zorunludur" (Title is required) | `Ticket.Title` display name "Konu" | `PortalSmokeTests`, `EkranMetinleriTests` updated |
| B-05 | Notification bell, user menu, empty states, reports (dark theme) | Bootstrap 5.1 writes fixed colors to the dropdown menu and the `text-body` / `text-success` / `code` utilities; text was unreadable in the dark theme (1.05:1 – 4.07:1) | `theme.css`: dropdown color and these utilities bound to theme variables | — (visual; measured with a page scan) |

Note about the test tool: the Chrome extension's keyboard input did not pass some Turkish characters and some clicks; these steps were done from within the page (form submission / value assignment). This is not an application issue.

## Screenshots

Screens taken in this run: [`docs/screenshots/`](../screenshots/README.en.md)
