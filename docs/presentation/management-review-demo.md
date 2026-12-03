# Management review — demo scenario (SDS-265)

How to show the ISO 9001 cl. 9.3 "management review" package in the presentation, where each number comes from, and how the screen and the CSV output match.

**Screen:** `/Reports/ManagementReview` · **CSV:** `/Reports/ManagementReviewCsv`
**Authorization:** Agent / Administrator only. End users cannot access either address (test: `ReportCsvTests.Rapor_csv_uclari_son_kullaniciya_kapali`).

---

## Preparation before the demo

```bash
cd ServiceDesk/ServiceDesk
reset-demo.bat            # Windows   (macOS/Linux: ./reset-demo.sh)
dotnet run
```

The package is read-only: it creates no records and does not change the schema. You can open the same period as many times as you like.

> If you want the report to look full, reset with more requests: `reset-demo.bat 300`. The sample data also produces SLA breaches, low-rated surveys, nonconformities and escalations.

## Step-by-step scenario

| # | Step | What to say |
|---|---|---|
| 1 | Sign in with `admin@servicedesk.local` / `admin123`, choose the **SMS** OTP channel, take the code from the demo box on the sign-in screen | The administrator role is required; the package is the input to the management review |
| 2 | Left menu → **Reports → Management review** | The cl. 9.3 inputs from scattered screens on a single periodic page |
| 3 | Leave the period empty, **Apply** | Default period: the **last 3 months** including the current month (a quarter). The review is not a daily screen |
| 4 | Show the **1 · Indicators** section at the top | Next to each indicator there is the **previous period of equal length** and a change arrow. The direction depends on the indicator: an increase in SLA compliance is good, an increase in mean resolution time is bad |
| 5 | **2 · Nonconformities and corrective actions** | Breakdown by source (SLA breach / low satisfaction / manual) + on-time rate + **effectiveness verification rate** (cl. 10.2.1 d) |
| 6 | **3 · Survey results and CSAT trend** | Next to the average, the quality of the measurement itself: how many responses came in, response rate, below-threshold responses. A 4.8 from two responses does not represent the period |
| 7 | **4 · Knowledge base and unanswered questions** | Continual improvement input (cl. 10.3): articles never used / outdated / with negative votes, and the questions the chatbot couldn't answer |
| 8 | **5 · Storage and retention** | Adequacy of resources (cl. 9.3.2 d): file volume, files past retention, files that did not pass the scan |
| 9 | **6 · Escalation** and **Change approvals** | Process performance: escalation levels, approval rate, mean decision time |
| 10 | Press **Download CSV** | The period on screen is carried to the CSV as is (the link carries the `From`/`To` parameters). The file opens with a double click in Turkish Excel |
| 11 | Press **Print** | The menu, top bar and filter form are not printed; sections are not split in the middle of a page |

> The screen can be shown in English with the **TR / EN** button; the CSV then gets English column headers, while its rows keep the Turkish format because they are meant for Turkish Excel.

## Period logic

| Concept | Rule |
|---|---|
| Period | `From` – `To`, **the end day is inside the period** (if 30 November is selected, that day counts too) |
| Default | The 1st of the current month minus 2 months → today |
| Previous period | Same length, ending the day before this period's start |
| Reversed range | If `From > To` is given, it does not silently produce an empty report; it swaps the range |

---

## Screen ↔ CSV mapping

The CSV is in long format: `Bölüm;Gösterge;Değer;Önceki Dönem;Değişim` (Section;Indicator;Value;Previous Period;Change). The screen and the CSV are fed **from the same source** — both call `ManagementReviewService.BuildAsync(period)`, and the CSV rows are produced from the same report object by `ManagementReviewPolicy.CsvRows`. So the two cannot drift apart.

| Screen section | Indicator on screen | CSV `Bölüm` | CSV `Gösterge` | Where the value comes from |
|---|---|---|---|---|
| (header) | Selected period | `Dönem` | Review period / Number of days / KPI snapshot day / Report time | `ManagementReviewPeriod` |
| 1 · Indicators | Total requests, Resolved | `KPI` | Total requests, Resolved requests | `KpiSnapshot` (period total of daily snapshots) |
| 1 · Indicators | SLA compliance %, SLA breaches | `KPI` | SLA compliance (%), SLA breaches | `KpiService`: `100 × (total − breaches) / total` |
| 1 · Indicators | First response SLA compliance % | `KPI` | First response SLA compliance (%) | Only requests with a first response target are counted |
| 1 · Indicators | Mean resolution / first response (hours) | `KPI` | Mean resolution (hours), Mean first response (hours) | Average of `ResolvedAt − CreatedAt` |
| 1 · Indicators | Reopened | `KPI` | Reopened | Sum of `Ticket.ReopenCount` |
| 1 · Indicators | CSAT, survey responses, response rate, low-rated | `KPI` | Satisfaction (CSAT), Survey responses, Survey response rate (%), Low-rated responses | Average of `SurveyAnswer.Score`; low-rated = response average below `Quality:LowSatisfactionThreshold` |
| 2 · Nonconformity | Source rows + TOTAL | `Uygunsuzluk` | `<source> · total / open / in progress / closed` | `Nonconformity` records, by `DetectedAt` within the period |
| 2 · Nonconformity | Average closing, on-time rate | `Uygunsuzluk` | `<source> · average closing (days)`, `· on-time rate (%)`, `· overdue open` | `ClosedAt − DetectedAt`; on-time rate = share of `ClosedAt ≤ DueAt` |
| 2 · Nonconformity | Effectiveness verification % | `Uygunsuzluk` | `<source> · effectiveness verification (%)` | Share of closed records with `EffectivenessVerified = true` (cl. 10.2.1 d) |
| 3 · Survey | Responses, average, below threshold, response rate, comments | `Anket` | Responses, Average score, Below-threshold responses, Response rate (%), Commented | `SurveyResponse` + `SurveyAnswer` |
| 3 · Survey | Per-question average (weak dimension) | `Anket` | `Soru · <question text>` | Average per question; answer count in the `Değişim` column |
| 3 · Survey | CSAT trend (monthly) | `Anket eğilimi` | `<month>` | Monthly average of response averages |
| 4 · Knowledge base | Published / draft / awaiting approval | `Bilgi bankası` | Published articles, Draft / awaiting approval / rejected | `KnowledgeArticle.Status` |
| 4 · Knowledge base | Requests resolved with an article | `Bilgi bankası` | Requests resolved with an article | `Ticket.ResolvedByArticleId` |
| 4 · Knowledge base | Never used / outdated / negative | `Bilgi bankası` | Never used, Outdated usage, With negative feedback | `KnowledgeUsagePolicy` thresholds |
| 4 · Knowledge base | Most used / to review lists | `Bilgi bankası · en çok kullanılan`, `· gözden geçir` | article title | `UsedCount`, `LastUsedAt`, votes |
| 4 · Knowledge base | Unanswered questions | `Chatbot`, `Chatbot · en çok sorulan` | Unanswered question / times asked | `ChatbotQuestion` (`IsResolved = false`) |
| 5 · Storage | Request attachment / evidence / total (files, bytes) | `Depolama` | Request attachment, Nonconformity evidence, Total, Uploaded in the period | `Attachment` + `NonconformityAttachment` |
| 5 · Storage | Awaiting cleanup, retention expired | `Depolama` | Removed awaiting cleanup, Retention expired | Soft delete + `Uploads:Retention:Days` |
| 5 · Storage | Suspicious / could not scan | `Depolama` | Suspicious / could not scan / not scanned | `Attachment.ScanStatus` |
| 5 · Storage | Retention policy summary | `Saklama politikası` | Cleanup on, Retention period (days), Orphan file scan | `appsettings.json → Uploads` |
| 6 · Escalation | Total, manual/automatic, affected requests, backup, average delay | `Eskalasyon` | same names | `EscalationRecord`, by `OccurredAt` within the period |
| 6 · Escalation | Level breakdown | `Eskalasyon` | `Seviye <n>` (Level n) | `EscalationRecord.Level` |
| 6 · Change approvals | Change requests, pending, approved/rejected, approval rate | `Onay` | same names | Change requests **opened** in the period |
| 6 · Change approvals | Decisions made, as delegate, resubmitted, mean decision time | `Onay` | same names | `ChangeApproval.DecidedAt` within the period |

**No missing section:** the 6 sections on screen are fully covered by the 14 section labels in the CSV. Test: `ReportCsvTests.ManagementReviewCsv_bom_ayirici_turkce_karakter_ve_ondalik` looks for all required sections.

### One sentence to say in the presentation

> The screen and the CSV are fed by the same calculation: both call `ManagementReviewService.BuildAsync(period)`, and the CSV only turns the same report object into long format. Fixing an indicator in one place fixes both.

---

## CSV format (verified)

`ReportCsvTests` checks each item at byte level with a real HTTP download:

| Property | Value | Why |
|---|---|---|
| Encoding | UTF-8 + **BOM** (`EF BB BF`) | Without a BOM, Excel opens the file with the system code page and Turkish characters break |
| Field separator | **`;`** | Excel's list separator in the Turkish locale; the file splits into columns with a double click |
| Decimal separator | **`,`** (comma) | `;` goes together with the decimal comma. Written with a dot, Excel takes the dot for a thousands separator and leaves the cell as **text**; sums and charts don't work |
| Quoting | A cell containing `;` `"` CR or LF is quoted, inner quotes are doubled | Article titles / chatbot questions are user data; they must not shift rows |
| Formula protection | A `'` is prepended to a **non-numeric** cell starting with `=` `+` `-` `@` | CSV formula injection. Negative numbers (`-5,2`) count as numbers and don't get the apostrophe |
| Line ending | `\r\n` | Excel compatibility |

### Opening check in Turkish Excel (can be shown during the demo)

1. Download the CSV → **double-click** the file (no import wizard needed).
2. Show that the columns are split as `Bölüm / Gösterge / Değer / Önceki Dönem / Değişim`.
3. Click a rate in the `Değer` column: the formula bar shows a number, and the cell is **right-aligned** (a number) — not text.
4. Show that an article title with Turkish characters (e.g. "Yazıcı kağıt sıkışması giderme") appears correctly.

---

## Number format note

The application culture is pinned to `tr-TR` in `Program.cs` (SDS-350), so the screen and the CSV use the same Turkish number format on every machine. In the English interface, numbers on screen are shown with a decimal point (e.g. `36.8%`); the CSV keeps the Turkish format because it is meant for Turkish Excel.
