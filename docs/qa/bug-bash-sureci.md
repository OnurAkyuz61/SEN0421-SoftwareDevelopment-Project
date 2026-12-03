# Bug-bash process: find → prioritize → distribute → regression → close

Bug list: **Sheets → "SDS Hata Listesi" (SDS Bug List)** (can also be imported into Google Sheets; the same columns are in `docs/qa/hata-listesi-sablonu.csv`).

## 1. Finding (Wednesday–Thursday)

| Source | Who | Output |
|---|---|---|
| `qa-kontrol.bat` (build, all tests — 1263, package scan, migration) | Rana | Broken test → row, Source = "QA test" |
| `tarayici_testi.py` (4 browsers × 4 roles, all links) | Rana | `hatalar.csv` → paste into Sheets, Source = "Browser scan" |
| Manual exploration: role × screen scenarios in the "Test Plan" tab | Everyone for their own role | Row + screenshot |
| Real Safari / iPhone | The member with a Mac | Row, Browser = Safari |

**A good bug record:** one bug, one row. Steps are numbered and reproducible; expected and actual are written separately; a screenshot or the `sonuc/ekran/...png` path is added.

## 2. Prioritization (Thursday evening, 15 min)

| Priority | Definition | Example | Target time |
|---|---|---|---|
| **Critical** | Security vulnerability, data loss, bug that stops the demo flow | XSS, seeing someone else's request, cannot sign in | Same day |
| **High** | The main flow works but gives a wrong result, 500 error | SLA calculated wrong, CSV downloads empty | Friday |
| **Medium** | Side-flow bug, breakage specific to one browser, 404 link | Date picker in Firefox, broken menu link | Monday |
| **Low** | Visual / text, improvement | Alignment, typo | After the demo |

## 3. Distribution

The **Owner** column of each row is set to the owner of the area where the bug was found. Ownership follows the task distribution in the Task Manager. The owner sets the "Status" to **Assigned → Fixing**. Whoever fixes it writes the bug number in the commit / PR message (e.g. `BUG-014: Firefox date picker`).

## 4. Regression (retest)

When the fix arrives, **the person who found it** (otherwise Rana):
1. Repeats the steps in the row.
2. Runs `qa-kontrol.bat`. No test may break, and the fix must not break anything else.
3. If the bug can be turned into an automated test, a test is written. This week's XSS, DevLogin and catalog fixes were done this way.
4. Status: **Verified**. If it can be reproduced again it becomes **Reopened** with a note.

## 5. Closing

When all **Critical** and **High** rows are "Verified":
- A final `qa-kontrol.bat` + `tarayici_testi.py` round is run. The result files are put under `docs/qa/sonuclar/` with the date.
- The rows are set to **Closed**. Medium / Low ones are either closed or moved to the next sprint as "Deferred" (with a reason).
- The **Summary** tab in Sheets (priority × status counts) is added to the presentation.

## Status values

`New` → `Assigned` → `Fixing` → `Awaiting test` → `Verified` → `Closed`  
Side statuses: `Reopened`, `Deferred`, `Not a bug`, `Duplicate`
