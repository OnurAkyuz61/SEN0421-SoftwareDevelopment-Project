# Browser test — whole-site scan

Visits every link on the site in Chrome, Firefox, WebKit (Safari's engine) and Edge, for the User / Agent / Administrator roles and a signed-out visitor. It finds 404 / 500, broken links, files that fail to load, JavaScript console errors, CSP violations and authorization gaps, and takes a screenshot of every page.

```bat
pip install -r requirements.txt
python -m playwright install chromium firefox webkit

rem The application must be running in a separate window (Development):  cd ServiceDesk\ServiceDesk  &&  dotnet run
python browser_test.py
```

Result: `results/report.html` (browse), `results/bugs.csv` (paste into the bug list), `results/screens/*.png`.

For options see `python browser_test.py --help` (`--url`, `--browser`, `--role`, `--max-pages`, `--output`, `--mobile`, `--no-screenshots`, `--show`; the old Turkish option names still work). Details: [docs/qa/browser-compatibility.md](../../../docs/qa/browser-compatibility.md)

The script only navigates with GET and does not submit forms; still, run it on the demo database.
