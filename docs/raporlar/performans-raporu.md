# Performance report (SDS-354 / SDS-355)

Measurement of the list screens with 1000-request demo data, the fixes made and a review of the database indexes.

## Measurement method

**Environment:** SQL Server LocalDB (`MSSQLLocalDB`), ASP.NET Core 8, net8.0, Windows 11 (the measurement was taken before the .NET 10 migration; the query counts do not depend on the runtime version).
**Data:** 1000 requests — generated with the scalable mode of `DevDataSeeder` (SDS-357): 1000 requests, 1000 comments, 366 survey responses (1098 answer rows), 209 nonconformities, 156 escalations, 222 change details; opening dates spread over 125 days.
**Database:** the measurement was done in a **separate** database named `ServiceDeskPerfTest`; the development database `ServiceDeskDb` was not used, and the measurement database was dropped at the end.

The measurement infrastructure is in the test project and can be run again:

```bash
cd ServiceDesk
SERVICEDESK_PERF=1 SERVICEDESK_PERF_TICKETS=1000 dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj --filter ListPerformanceTests
```

| File | Job |
|---|---|
| `ServiceDesk.Tests/Integration/PerfHarness.cs` | `SqlCommandCounter` (counts the SQL commands executed through an EF `DbCommandInterceptor`), `PerfFactory` (starts the application with the real `Program.cs` but connected to the measurement database), `PerfFactAttribute` (skips the test if the environment variable is missing) |
| `ServiceDesk.Tests/Integration/ListPerformanceTests.cs` | Opens all list / report screens, produces a query count + duration table; also dumps the `/Dashboard` queries |

Each page is warmed up once, then requested 5 times; the table shows the **median** duration and the **highest** measured query count. Pages are opened with a session that went through the real sign-in flow (password → OTP → code), so the measurement covers the middleware, filters, controller and Razor view as a whole.

### An honest note on the reliability of the measurement

Because the first measurement round was taken with a cold LocalDB and a cold file cache, **untouched screens** also looked faster (e.g. `/Audit` 19.5 ms → 7.2 ms). Since this was misleading, the fixes were temporarily reverted with `git stash` and a new "before" measurement was taken **at the same temperature**; the table below is this fair comparison.

- **The query count is repeatable:** in two separate "after" runs the per-screen counts were exactly the same (total 201).
- **Duration fluctuates:** for the same code there is up to ±50% difference between two runs (Dashboard 23.7 / 42.3 ms). That's why both "after" runs are given in the table and **duration differences under 5 ms were not considered meaningful.**

## Measurement results (1000 requests)

| Screen | Before (queries) | After (queries) | Before (ms) | After (ms, 2 runs) | Change made |
|---|---|---|---|---|---|
| Dashboard | 27 | **19** | 35.2 | 23.7 / 42.3 | 8 separate `COUNT`s → a single conditional sum; CSAT SQL `AVG` |
| Requests (list) | 8 | 8 | 8.8 | 8.8 / 9.1 | — (index: `IsDeleted, CreatedAt`) |
| Requests (filtered) | 8 | 8 | 13.0 | 10.0 / 10.6 | — (index: `Status, CreatedAt`) |
| Requests (search) | 8 | 8 | 21.0 | 32.2 / 22.7 | — (`LIKE '%...%'`, not sped up by an index) |
| Requests (archive) | 7 | 7 | 8.1 | 7.3 / 8.3 | — |
| Users | 10 | 10 | 8.7 | 9.3 / 9.5 | — |
| Sign-in attempts | 10 | 10 | 10.6 | 7.7 / 10.7 | — |
| Audit log | 7 | 7 | 7.9 | 7.2 / 7.5 | — |
| Audit (critical) | 7 | 7 | 6.4 | 8.7 / 7.0 | — |
| Notifications | 7 | 7 | 7.9 | 7.2 / 7.5 | — |
| Knowledge base | 9 | 9 | 11.6 | 11.3 / 13.8 | — |
| Knowledge base (search) | 9 | 9 | 9.3 | 8.3 / 9.3 | — |
| **Nonconformities** | 8 | 9 | **63.9** | **14.9 / 21.4** | Pagination added (all records were fetched with 5 `Include`s) |
| Survey results | 10 | 11 | 19.6 | 20.3 / 22.5 | Scan of all answer rows → two `GROUP BY`s |
| Report: escalation | 18 | **14** | 16.2 | 15.8 / 27.5 | 5 separate aggregates → a single conditional sum |
| Report: nonconformity | 8 | 8 | 17.1 | 10.8 / 12.0 | — |
| **Report: management review** | **48** | **27** | 35.6 | 26.7 / 27.4 | 27 separate `COUNT`/`SUM`s in the storage and operations sections → 5 queries |
| Report: staff effort | 9 | 9 | 7.5 | 7.7 / 10.4 | — |
| Report: article usage | 9 | 9 | 7.2 | 8.3 / 7.4 | — |
| **Portal (my requests)** | 3 | 5 | **40.9** | **9.3 / 9.2** | Pagination added; counters in a single SQL query |
| **Total** | **230** | **201** | | | |

Every authenticated page has 2 built-in queries (the signed-in user + the active session check); that's why no screen goes below 7 queries.

### Real gains beyond the noise

1. **`/Nonconformities` 63.9 ms → 14.9–21.4 ms (≈ 70% faster).** It was the slowest screen.
2. **`/Portal` 40.9 ms → 9.2–9.3 ms (≈ 77% faster).** All 1000 requests of the demo user were fetched at once.
3. **`/Reports/ManagementReview` 48 → 27 queries (44% fewer).** It was the screen running the most queries.
4. **`/Dashboard` 27 → 19 queries (30% fewer).**

Duration differences on the other screens are at the limit of measurement noise; for them, **an unchanged query count** is the expected result anyway.

### Three screens where the query count INCREASED

This is not a regression but a deliberate trade-off:

| Screen | Queries | Reason |
|---|---|---|
| Nonconformities | 8 → 9 | Pagination adds a `COUNT` query; in return 20 rows are fetched instead of hundreds of rows + their relations |
| Portal | 3 → 5 | Pagination `COUNT` + a conditional sum for the counters; in return 20 rows instead of 1000 |
| Survey results | 10 → 11 | Two `GROUP BY`s instead of pulling a whole table into memory and calculating with LINQ; data transfer does not grow with the row count |

## Fixes made

### 1. Two unpaginated lists (`PortalController`, `NonconformitiesController`)

`/Portal` fetched **all** of the user's requests and `/Nonconformities` **all** nonconformities (plus five `Include`s: request, owner, verifier, article, evidence files + uploader) in one go. `Paging.ToPageAsync` was added to both (20 per page, the same as the other lists in the project).

**Visible behaviour change — one place only:** these two tables now have a pagination bar; not all records are listed on the same screen. The **numbers** at the top of the screen **did not change**: the Total / Open / Resolved counters on `/Portal` and the open record counter on `/Nonconformities` are still calculated over all records, but with a single SQL query instead of in memory.

### 2. Repeated `COUNT` queries → a single conditional sum

Scalar queries scanning the same table one after another were reduced to a single `SELECT`. EF translates them as `SUM(CASE WHEN ... THEN 1 ELSE 0 END)`; verified from the `/Dashboard` query dump:

```sql
SELECT TOP(1) COUNT(*) AS [Toplam],
       COALESCE(SUM(CASE WHEN [t0].[IsSlaBreached] = CAST(1 AS bit) THEN 1 ELSE 0 END), 0) AS [IhlalToplam],
       ...
```

| File | Before | After |
|---|---|---|
| `DashboardController` | 8 `COUNT`s (total, breach, first response measured/breached, open, open+unassigned, awaiting approval, open+breached) + 2 nonconformity `COUNT`s | 2 queries |
| `ReportsController.Escalations` | 5 aggregates (manual, automatic, backup, priority raised, average delay) | 1 query |
| `ManagementReviewService.StorageAsync` | 13 `COUNT`/`SUM`s (two tables) | 2 queries |
| `ManagementReviewService.OperationsAsync` | 14 aggregates (escalation, change, approval decision) | 3 queries |

### 3. SQL aggregate instead of a full table scan

| Place | Before | After |
|---|---|---|
| `DashboardController` CSAT | All `SurveyAnswers.Score` rows pulled into memory and `Average()` | `AVG(CAST([Score] AS float))` — a single scalar |
| `SurveysController.Index` | All answer rows (`QuestionId`, `Score`) pulled into memory and the average, score distribution and per-question average calculated with LINQ | `GROUP BY Score` + `GROUP BY QuestionId`; the overall average is derived from the distribution |

In both, the data read grew linearly with the number of requests; it is now constant.

### Verifying that the numbers did not change

The `ListPerformanceTests.Dashboard_sayilari_eski_hesapla_ayni` test reads the dashboard counters from the database **the old way** (each one a separate `COUNT`) on the 1000-request data and compares them with what is written on screen: open requests, awaiting assignment, awaiting approval, SLA breaches, total requests and CSAT. The test passes — the conditional sums are translated correctly and the soft-delete filter is not lost.

All unit + integration tests also passed at the time: **585 passed, 0 failed** (3 performance tests are skipped because the environment variable is not given).

### Finding about N+1

**Lazy loading is off** in the project (no `UseLazyLoadingProxies`, navigation properties are not `virtual`). So the classic N+1 form "a query is sent when a relation is touched in a view loop" **cannot occur** in this application: a missing `Include` produces `null`, not a silent query. Places that open queries inside loops were also scanned; none were found on list screens. The two places found are on write / background paths and outside the scope of this task — they were written under "next steps".

---

## Indexes (SDS-355)

### Existing indexes verified (not added again)

| Table / column | Status | For which query |
|---|---|---|
| `Tickets(Number)` unique, filtered `Number IS NOT NULL` | Already existed | Search by request number |
| `Tickets(AssigneeId)` | Already existed | Staff's own requests, workload |
| `Tickets(CategoryId)`, `Tickets(ServiceItemId)` | Already existed (FK) | Category / service item filter |
| `Tickets(ApprovalStatus)` | Already existed | Requests awaiting approval |
| `Tickets(Status, SlaDueAt)` | Already existed | `SlaMonitorService`: overdue open requests |
| `Notifications(RecipientId, ReadAt, CreatedAt)` | **Already existed** | Notification list + unread counter. Fully covers the "notification read status" need in the task text; no new index needed |
| `Nonconformities(Status, DueAt)` | Already existed | `/Nonconformities` ordering, due-date reminder |
| `TicketComments(TicketId, CreatedAt)`, `TicketHistory(TicketId, ChangedAt)` | Already existed | Request details timeline |
| `AuditLogs(Action, CreatedAt)`, `AuditLogs(UserId, CreatedAt)` | Already existed | Audit log filters |

### Indexes added and removed

Migration: `20261129182442_IndeksGozdenGecirme` (generated with dotnet-ef **8.0.10**; the `AppDbContextModelSnapshot.cs` diff only contains these three index changes, no other difference).

Because every `Ticket` query has the global soft-delete filter (`!IsDeleted`) on top, `IsDeleted` was chosen as the first column of the ordering indexes.

| Index | Action | For which query | Measured effect |
|---|---|---|---|
| `Tickets(IsDeleted, CreatedAt)` | **Added** | `/Tickets`: `WHERE IsDeleted = 0 ORDER BY CreatedAt DESC` + the pagination `COUNT` | Duration difference at the noise limit (8.8 → 8.8 / 9.1 ms). 1000 rows is small for SQL Server; the index pays off as the table grows |
| `Tickets(Status, CreatedAt)` | **Added** | `/Tickets?status=...`: filter by status and sort by date | 13.0 → 10.0 / 10.6 ms |
| `Tickets(RequesterId, CreatedAt)` | **Added** | `/Portal`: `WHERE RequesterId = @id ORDER BY CreatedAt DESC` | Together with pagination 40.9 → 9.2 ms |
| `Tickets(Status)` | **Removed** | — | Already redundant: the `Tickets(Status, SlaDueAt)` index starts with `Status` and served the same lookups. The new `(Status, CreatedAt)` was added on top |
| `Tickets(CreatedAt)` | **Removed** | — | Covered by the new `(IsDeleted, CreatedAt)` index; there is no query filtering on `CreatedAt` alone (every Ticket query carries the `IsDeleted` condition) |
| `Tickets(RequesterId)` | **Removed** | — | The index EF generated automatically for the FK. The new `(RequesterId, CreatedAt)` index starts with `RequesterId`, so FK lookups are served the same way |

**Net result: the number of indexes did not change (3 removed, 3 added).** Write cost did not increase, and read queries now get the filter + sort pair from a single index. No single-column index was added.

---

## Next steps (not fixed, considered risky)

1. **The MTTR calculation reads all resolved requests.** `/Dashboard` still has this query:
   ```sql
   SELECT [t].[CreatedAt], [t].[ResolvedAt] FROM [Tickets] AS [t]
   WHERE [t].[IsDeleted] = 0 AND [t].[ResolvedAt] IS NOT NULL
   ```
   It grows linearly with the number of resolved requests (~600 rows at 1000 requests, ~60,000 at 100,000). Calculating it in SQL creates a dependency on `DATEDIFF`, i.e. a SQL Server-specific function; the page would not open in the SQLite database of the integration tests (the comment in the code explains this decision). **Recommendation:** read MTTR from `KpiSnapshots` or use a provider-specific calculation path. Not touched for now because it also concerns the tests' database provider.

2. **The `Tickets(IsDeleted, DeletedAt)` index was not added.** The `/Tickets/Archived` screen runs `WHERE IsDeleted = 1 ORDER BY DeletedAt DESC` and no index covers it. Since the demo data has no archived requests, no measurable benefit could be shown; the archive is also a small subset of the requests. It should be added if the archive grows.

3. **The `AuditLogs(CreatedAt)` index was not added.** The unfiltered `/Audit` screen does `ORDER BY CreatedAt DESC`; the existing indexes start with `Action` and `UserId`. Since `AuditLogs` is the fastest-growing table (it grows with every action), it will be needed in the medium term. At the current volume the screen takes 7.2–7.5 ms.

4. **Request search works with `LIKE '%...%'`.** `/Tickets?q=...` measured 21–32 ms; no index speeds up this pattern (no SQL Server full-text). The same limitation exists in the knowledge base search (`docs/raporlar/chatbot-cevap-kalitesi.md`). Full-text search is a separate job.

5. **Two places opening queries inside a loop** (not list screens, but write / background paths):
   - `DepartmentTransferReassignment`: `TeamRoundRobin.AssignAsync` is called for each moved open request. If the department of a staff member with many requests changes, as many queries run as there are requests.
   - `Notifications/DailyDigestService`: separate counter queries for each user.
   Both are rarely running paths; the user does not wait on a list screen. Still, they should be turned into bulk (set-based) writes if the request volume grows.

6. **Measured durations fluctuate on LocalDB.** For a more reliable duration comparison the measurement should run on a real SQL Server instance with more repetitions. The query count metric is not affected by this noise; it is healthier to use it for regression tracking.
