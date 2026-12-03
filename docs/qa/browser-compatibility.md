# Browser compatibility and whole-site scan

## Automated scan: `ServiceDesk/tools/browser-test/browser_test.py`

A script visits **all links** on the site in four browsers and three roles (plus a signed-out visitor) and reports:

| Check | How |
|---|---|
| 404 / 500 pages | The HTTP status code of each page |
| Broken links | Every `<a href>` on the page is requested separately; those returning 4xx / 5xx are written |
| Files that fail to load | CSS / JS / image / font requests returning 4xx or failing |
| JavaScript console errors | `console.error`, uncaught exceptions (`pageerror`) |
| CSP violations | `securitypolicyviolation` events. Shows whether the new security header broke anything |
| Authorization | Does a page open that the role should not open? (e.g. User → `/Users`) |
| CSV download | `…Csv` endpoints are requested; status code and content type are checked |
| Screenshot | Every page × browser × role, full page |

Outputs (`results/` folder):
- `report.html`: summary, findings and a screenshot gallery
- `bugs.csv`: **the same columns as the bug list template**; pasted directly into Sheets
- `pages.csv`: every visited page, status code and load time

The script only navigates with GET and does not submit forms. It skips state-changing addresses such as sign-out and opening notifications.

### Setup and running (Windows)

```bat
pip install playwright
python -m playwright install chromium firefox webkit

rem window 1: the application (Development environment, for the DevLogin buttons)
cd ServiceDesk\ServiceDesk
dotnet run

rem window 2: the scan (~10-15 min, 4 browsers x 4 roles)
cd ServiceDesk\tools\browser-test
python browser_test.py
rem additionally for the phone screen:
python browser_test.py --mobile --output results-mobile --browser chromium webkit
```

Edge uses the Edge installed on the computer through the `msedge` channel (it comes installed on Windows).

### About Safari

There is no real Safari on Windows. `webkit` in the script is Safari's **engine** (the same rendering and JavaScript engine) and catches the vast majority of bugs. For a definitive result, **the team member with a Mac**:
1. Runs the same script with `--browser webkit`.
2. Does the manual checklist below once in real Safari.

## Compatibility matrix

Test results are filled in on the **Sheets → "Tarayıcı Matrisi" (Browser Matrix)** tab. Rows:

| Screen | Chrome | Firefox | Safari | Edge | Phone (Chrome / Safari) |
|---|---|---|---|---|---|
| Sign-in: email + password, eye icon, Caps Lock warning | | | | | |
| OTP: 6 boxes, paste, autofill from SMS, countdown | | | | | |
| Portal: request list, popup details, new request + drag-and-drop attachment | | | | | |
| Portal: autofill when a service is selected (`applyServiceItem`) | | | | | |
| Admin: Dashboard charts (Chart.js) | | | | | |
| Admin: request list filter / pagination / CSV download | | | | | |
| Admin: request details (comment, attachment, escalation, merge) | | | | | |
| Approvals, delegation date picker | | | | | |
| Notification bell (counter polling) | | | | | |
| Session timeout dialog | | | | | |
| Dark / light theme switch | | | | | |
| TR / EN language switch | | | | | |
| Chatbot window | | | | | |
| Print (request details, management review) | | | | | |
| Error pages (404 / 403) | | | | | |

### Things to check especially in Safari / WebKit

- `<input type="date">` / `datetime-local` (delegation, plan window): Safari's date picker looks different; the value must come as `yyyy-MM-dd`.
- `autocomplete="one-time-code"` (OTP): on iPhone the code suggestion from SMS should appear above the keyboard.
- `backdrop-filter` (top bar blur): old Safari versions require the `-webkit-` prefix.
- File drag-and-drop and pasting a screenshot with `Ctrl+V` / `⌘+V`.
- Session cookie: Safari's "prevent cross-site tracking" setting must not block the `SameSite=Lax` cookie.
