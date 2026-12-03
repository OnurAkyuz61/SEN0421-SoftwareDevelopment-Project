# Security review — OWASP Top 10 (2021)

**Scope:** ServiceDesk `main` (after Sprint 3), ASP.NET Core MVC (reviewed on 8, now .NET 10)  
**Review:** Rana Neslihan Kurt · December 2026 (bug-bash week)  
**Method:** Source code review + automated integration tests + proof of concept in a real browser (Chromium)

## Summary

| Result | Count |
|---|---|
| Vulnerabilities found and fixed | 4 (1 high, 2 medium, 1 low) |
| Library vulnerability mitigated | 1 (CVE-2025-3573, medium) |
| Control areas found without issues | IDOR, CSRF, open redirect, SQL injection, authentication, session |
| Consciously accepted risks | 2 (below) |

The most important finding: **stored XSS through an attachment's file name (BUG-001)**. A normal user, by uploading a file with a specially crafted name, could run code in the browser of the agent or administrator who tried to delete that file. Fixed; in addition, a nonce-based Content-Security-Policy was added to all pages. From now on, even if a similar mistake is made, the browser will not run the inline script.

---

## Findings

### BUG-001 · Stored XSS from the file name — **High** · Fixed

| | |
|---|---|
| OWASP | A03 Injection (XSS) |
| Location | `Views/Shared/_AttachmentList.cshtml`, `Views/Shared/_EvidenceList.cshtml` |
| Who triggers it | Any user who can upload an attachment (including end users) |
| Who is affected | Staff / administrator who presses "Remove" to delete the file |

**Problem.** The delete button was:

```html
<button onclick="return confirm('&quot;@f.FileName&quot; kaldırılsın mı? …');">
```

Razor encodes the file name as HTML (`'` → `&#x27;`), but the browser **decodes these back** before passing the attribute value to JavaScript. HTML encoding provides no protection in this context (a JavaScript string inside an HTML attribute). `UploadPolicy.SafeFileName` also does not strip the `'`, `+`, `(`, `)` characters.

**Proof of concept.** A valid PNG named `a'+(window.HACKED=1)+'.png` was uploaded; with the old code, pressing "Remove" in Chromium set `window.HACKED === 1`. In a real attack this code could perform actions such as closing requests or changing user roles with the staff member's session (since the antiforgery token is on the page).

**Fix.**
1. Inline event attributes (17 of them, 9 views) were removed. They were replaced with `data-confirm="…"` and `data-sd-action="print|back"` attributes. The text is passed to `confirm()` as **plain text** in `wwwroot/js/ui-actions.js`.
2. A Content-Security-Policy was added to all pages (BUG-004). `script-src` only allows `'self'` and a per-request nonce, so even if a similar mistake is made again the inline script will not run.

**Verification.** The new code was tried in Chromium with the same file name: the confirmation dialog shows the name as plain text, and `window.HACKED` stays undefined. Automated test: `GuvenlikTaramasiTests.Dosya_adindaki_tirnak_JavaScripte_kacamaz`. In addition, `Sayfalarda_satir_ici_olay_ozniteligi_ve_noncesiz_betik_yoktur` verifies that no inline event attributes remain on nine screens.

### BUG-004 · Missing security headers — **Medium** · Fixed

| | |
|---|---|
| OWASP | A05 Security Misconfiguration |
| Previous state | Only `X-Content-Type-Options: nosniff` (attachments also had a sandbox CSP) |

**Added** (`Services/SecurityHeaders.cs`, settings in `appsettings.json → SecurityHeaders`):

| Header | Value | Against |
|---|---|---|
| `Content-Security-Policy` | `default-src 'self'; script-src 'self' 'nonce-…'; style-src 'self' 'unsafe-inline' fonts.googleapis.com; font-src 'self' data: fonts.gstatic.com; img-src 'self' data: blob:; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'` (+ `upgrade-insecure-requests` in production) | XSS, data exfiltration, clickjacking |
| `X-Content-Type-Options` | `nosniff` | Content type sniffing |
| `X-Frame-Options` | `DENY` | Clickjacking (older browsers) |
| `Referrer-Policy` | `strict-origin-when-cross-origin` | Leaking request numbers in the address bar to external sites |
| `Permissions-Policy` | `camera=(), microphone=(), geolocation=(), payment=(), usb=()` | Abuse of browser features |
| `Cross-Origin-Opener-Policy` | `same-origin` | Access from a window opened by another site |
| `Server` | *(not sent)* | Disclosure of the server software |

Inline `<script>` blocks (11 of them) carry `nonce="@Context.CspNonce()"`.

**Verification:** `GuvenlikTaramasiTests` (headers, nonce matching, the attachment sandbox CSP is preserved), `CanliOrtamTests.Canli_CSP_guvensiz_istekleri_httpsye_yukseltir`, `QaBirimTests` (CSP text).

**Rollout recommendation:** if an inline script was missed, the CSP blocks it. On the first day, run with `SecurityHeaders:CspReportOnly = true` and watch the browser console. The `tools/tarayici-testi` tool also reports CSP violations.

### BUG-003 · DevLogin returned 400 instead of 404 in production — **Low** · Fixed

| | |
|---|---|
| OWASP | A05 / A01 (information disclosure) |
| Location | `Filters/DevelopmentOnlyAttribute.cs` |

`[DevelopmentOnly]` was documented as "runs before everything, including antiforgery, and returns 404; even the existence of the address cannot be inferred". However, it was a *resource filter*. `[ValidateAntiForgeryToken]` is an *authorization filter*, and in MVC authorization filters run before resource filters (`Order` does not change this order). Result: in production, a `POST /Account/DevLogin` without a token got **400**, which revealed that the address exists. The filter was moved to the authorization stage (`IAuthorizationFilter`, `Order = int.MinValue`).

**Verification:** `CanliOrtamTests.DevLogin_belirtecsiz_istekte_404_doner` and `DevLogin_belirtecli_istekte_de_404_doner_ve_oturum_acmaz` (in the Production environment).

### BUG-002 · jquery-validation 1.19.5 — CVE-2025-3573 — **Medium** · Mitigated

Details: [kutuphane-taramasi.md](kutuphane-taramasi.md).

---

## OWASP Top 10 checklist

| # | Category | Status | Evidence / note |
|---|---|---|---|
| A01 | Broken Access Control: **IDOR** | ✅ | Portal request / attachment / comment endpoints check request ownership on the server (`FindMyTicketAsync`, `LoadPortalTicketAsync`, `AttachmentPolicy.CanView`). Unauthorized access returns **404**, so existence cannot be probed by trying record numbers. Tests: `AuthorizationMatrixTests` (role × screen matrix), `InternalNoteLeakTests`, `GuvenlikTaramasiTests.Kullanici_baskasinin_talebini_goremez`, `…yorum_yazamaz`. |
| A01 | **Open redirect** (`returnUrl` / `returnTo`) | ✅ | All endpoints using `returnUrl` (approval, notification, user actions, sign-in) are protected with `Url.IsLocalUrl`. After sign-in, `LocalRedirect` + excluding `/Account` are applied. `returnTo` only checks for the value `"modal"`; it is not used as an address. 7 attack payloads were tried (`//evil`, `/\evil`, `\\evil`, `https:evil`, `javascript:` …): `GuvenlikTaramasiTests.Giris_returnUrl…`, `Bildirim_okundu_returnUrl…`. |
| A01 | Role-based authorization | ✅ | `[AuthorizeRole]` on every controller. Coverage: `AuthorizationCoverageTests` (authorization attribute of every action), `AuthorizationMatrixTests`. Only an administrator can force sign-out: `GirisVeOturumSmokeTests.Destek_personeli_zorla_cikis_yapamaz`. |
| A02 | Cryptographic Failures | ✅ | Passwords use `PasswordHasher<AppUser>` (PBKDF2). OTP is generated with `RandomNumberGenerator` and compared in constant time. Only the SHA-256 hash of reset and invitation tokens is stored. The session cookie in production is `Secure; HttpOnly; SameSite=Lax` (`CanliOrtamTests.Oturum_cerezi_guvenli_ve_HttpOnly`). HSTS is on in production. |
| A03 | Injection: **XSS** | ⚠️→✅ | BUG-001 fixed. Razor encodes by default. The only `Html.Raw` use is `JsonSerializer.Serialize` output (safe). 4 places writing `innerHTML` in JS were reviewed: `article-suggest.js` uses `escapeHtml`, `upload.js` writes the file name with `textContent`, `portal-modals.js` writes HTML encoded on the server. Test: `Talep_basligi_ve_yorumdaki_html_kodlanir`. The English interface (`i18n.js`) only writes text nodes and attribute values, never HTML. |
| A03 | Injection: SQL | ✅ | No raw SQL (`FromSqlRaw` / `ExecuteSqlRaw`); all queries are parameterized through EF Core LINQ. |
| A04 | Insecure Design | ✅ | OTP send limit (4), code attempt limit (5), password attempt lockout (5 in 15 minutes), request rate limit (`RateLimiting`), concurrent session limit (1). All are in the smoke tests. |
| A05 | Security Misconfiguration | ⚠️→✅ | BUG-003, BUG-004. `appsettings.Production.json` + `ProductionReadiness` (the application does not start in production with LocalDB / a missing connection string). `AllowedHosts` restricted to the host name in production. The error page shows no technical details. |
| A06 | Vulnerable Components | ⚠️ | [kutuphane-taramasi.md](kutuphane-taramasi.md) |
| A07 | Identification & Auth Failures | ✅ | Two-step sign-in, lockout, absolute session time (8 hours), idle time (30 min, with warning), 90-day password renewal, banning the last 5 passwords, mandatory change at first sign-in. All are tested automatically: [smoke-testleri.md](smoke-testleri.md). |
| A08 | Software & Data Integrity | ✅ | **CSRF:** all POST endpoints that submit forms carry `[ValidateAntiForgeryToken]` (`AntiforgeryCoverageTests` scans all of them automatically). JSON endpoints (bulk assignment, chatbot, SLA API) are protected by content type: form types sent from another site get 415 (`JSON_ucu_siteler_arasi_form_turunu_kabul_etmez`). File uploads are checked for signatures. |
| A09 | Logging & Monitoring | ⚠️→✅ | The log is now written to a file (`Logs/servicedesk-YYYYMMDD.log`). The tracking number on the error page is found in the log together with the exception (`HataIzlemeKoduTests`). The audit log (`AuditLog`) already existed. |
| A10 | SSRF | ✅ | No address is built from user input for a server-side request. The chatbot's API address comes from configuration. |

## Consciously accepted risks

1. **`style-src 'unsafe-inline'`:** the views have 116 `style=""` attributes and Bootstrap writes inline styles. Style injection cannot run scripts; the risk is low. Next step: move the styles to CSS classes and remove this permission.
2. **The email channel can be turned off for critical notifications:** for SLA breach, escalation and approval-pending notifications the **in-app channel is locked** (cannot be turned off, even if the form is tampered with). The email channel is left as a personal preference by the team's current design decision (`NewFeatureTests.Kanal_secimi…` tests this explicitly). If email should be locked too, adding `EmailLocked` to `NotificationChannelPolicy` is enough.

## Running the tests

```bat
cd ServiceDesk
qa-kontrol.bat
```

Security tests alone: `dotnet test ServiceDesk.Tests --filter "FullyQualifiedName~GuvenlikTaramasi|FullyQualifiedName~CanliOrtam|FullyQualifiedName~QaBirim"`
