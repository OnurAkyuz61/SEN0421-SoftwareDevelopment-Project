# Library and package security scan

**Date:** 3 December 2026 · **Source:** OSV / GitHub Advisory / Snyk / GitLab Advisory databases

## Client libraries (`wwwroot/lib`)

| Library | Version in the project | Current | Known vulnerability | Decision |
|---|---|---|---|---|
| **jquery-validation** | **1.19.5** | 1.21.x | **CVE-2025-3573** (GHSA-rrj2-ph5q-jxw2): `showLabel()` writes the error text with `.html()`; XSS if the text contains a user-controlled value · CVSS 6.1 **Medium** · fixed in 1.20.0 | **Mitigated**, a file update is recommended ↓ |
| jquery-validation-unobtrusive | 4.0.0 | 4.0.0 | None | Current |
| jQuery | 3.6.0 | 3.7.1 | None. CVE-2019-11358 was fixed in 3.4.0, CVE-2020-11022/11023 in 3.5.0 | Low-priority update (3.7.1, compatible) |
| Bootstrap | 5.1.0 | 5.3.x | None. CVE-2024-6531 / CVE-2024-6484 only affect the 3.x–4.x carousel and were withdrawn | Low-priority update |
| Bootstrap Icons | 1.11.3 | — | None | Current |
| Chart.js | 4.4.1 | 4.4.x | None | Current |

### What was done for CVE-2025-3573

1. **Mitigation (added to the code):** a `showLabel` wrapper was added at the end of `wwwroot/js/validation-tr.js`. The error text is stripped of HTML before being written to the screen. If the library is 1.20+, instead of the wrapper it turns on the library's own `escapeHtml` setting, so there is no double escaping when the file is updated.
   - **Evidence (Chromium):** a field containing `data-val-required="<img src=x onerror=…>"` ran `window.XSS = 1` with the old code. With the new code the text was written as plain `&lt;img …&gt;` and the code did not run.
2. **Practical risk:** in this project the validation texts come from the model attributes on the server, not from user input. So the exploitation path is narrow. Still, CSP + the mitigation provide a second layer of protection.
3. **Permanent fix (recommended, 10 min):** replace `jquery.validate.js` and `jquery.validate.min.js` under `wwwroot/lib/jquery-validation/dist/` with version 1.21.0:
   ```
   https://cdn.jsdelivr.net/npm/jquery-validation@1.21.0/dist/jquery.validate.min.js
   https://cdn.jsdelivr.net/npm/jquery-validation@1.21.0/dist/jquery.validate.js
   ```
   Then run `dotnet test` and try a form validation in the browser (e.g. the empty request form).

## NuGet packages

| Package | Version | Note |
|---|---|---|
| Microsoft.EntityFrameworkCore.SqlServer | 10.0.14 | Updated with the .NET 10 migration (previously 8.0.10). Note from the QA week: the last patches of 8.0.x were at 8.0.3x. Current patches require `Microsoft.Data.SqlClient >= 5.1.7` and `System.Formats.Asn1 >= 8.0.2`. According to Snyk, Microsoft.Data.SqlClient versions before 5.1.3 have a high-severity vulnerability ("Unprotected Storage of Credentials", fixed in 5.1.3) |
| Microsoft.EntityFrameworkCore.Tools / Design | 10.0.14 | Development only |
| Microsoft.AspNetCore.Mvc.Testing, EF Sqlite | 10.0.14 | Test only |
| xunit 2.9.3, Test.Sdk 17.14.1, coverlet 6.0.4 | — | Test only |

**Command for a definitive result** (NuGet access is closed in this session, so `qa-kontrol.bat` runs it on your computer):

```bat
dotnet list ServiceDesk\ServiceDesk.csproj package --vulnerable --include-transitive
dotnet list ServiceDesk.Tests\ServiceDesk.Tests.csproj package --vulnerable --include-transitive
```

The output is written to section 4 of the `qa-sonuc-*.txt` file. If the result is anything other than **"has no vulnerable packages"**, the recommended path is to upgrade all EF Core packages (and `dotnet-ef` in `.config/dotnet-tools.json`) to the **same** 10.0.x patch (e.g. 10.0.14 → a newer 10.0.x): same major version, no code change needed. Then run `qa-kontrol.bat` again.

## Sources

- [OSV — GHSA-rrj2-ph5q-jxw2 / CVE-2025-3573](https://osv.dev/vulnerability/GHSA-rrj2-ph5q-jxw2)
- [GitLab Advisory — CVE-2025-3573](https://advisories.gitlab.com/npm/jquery-validation/CVE-2025-3573/)
- [Snyk — jquery-validation < 1.20.0 XSS](https://security.snyk.io/vuln/SNYK-JS-JQUERYVALIDATION-5952285)
- [OSV — CVE-2024-6531 (Bootstrap 4, withdrawn)](https://osv.dev/vulnerability/CVE-2024-6531)
- [Snyk — bootstrap](https://security.snyk.io/package/npm/bootstrap)
- [jQuery 3.6.0 security summary](https://www.safeguard.sh/resources/blog/jquery-3-6-0-vulnerabilities-guide)
- [Snyk — Microsoft.Data.SqlClient](https://security.snyk.io/package/nuget/microsoft.data.sqlclient)
- [NuGet — Microsoft.EntityFrameworkCore.SqlServer 8.0.29](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.SqlServer/8.0.29)
