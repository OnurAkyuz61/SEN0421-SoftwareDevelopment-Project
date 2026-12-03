# Verification and validation (V&V) report — IEEE 1012 style

**Product:** ServiceDesk (SDS-07)  
**Scope:** Sprint 1–4 final delivery  
**Result:** Verification and validation **accepted** (automated tests green; UAT 96/96 passed)

---

## 1. Purpose

To record that the requirements (RTM: `docs/standards/rtm-final.md`) are met in the code (verification) and that the stakeholder acceptance scenarios are satisfied (validation).

## 2. Strategy

| Level | Method | Tool / document |
|---|---|---|
| Unit | xUnit, pure rule classes | `ServiceDesk.Tests` (SLA, workflow, chatbot fake LLM, anonymization…) |
| Integration | `WebApplicationFactory` + in-memory SQLite | `ServiceDesk.Tests/Integration/*` |
| Smoke | Critical end-to-end flows | `docs/qa/smoke-tests.md` + corresponding test classes |
| Security | OWASP-focused automated + review | `GuvenlikTaramasiTests`, `docs/qa/security-review.md` |
| Performance | 1000-request seed measurement | `docs/reports/performance-report.md` |
| UAT / acceptance | Role-based manual + automated mapping | `docs/test/uat-acceptance-test.md` |
| Go-live readiness | Checklist + Production tests | `docs/guides/go-live-checklist.md`, `CanliOrtamTests` |

Single-command package: `ServiceDesk/qa-check.bat` | `./qa-check.sh`  
(build → tests → NuGet scan → migration chain → `/health`)

## 3. Verification summary

| Area | Evidence |
|---|---|
| Auth / OTP / session | `LoginOtpFlowTests`, `GirisVeOturumSmokeTests` |
| Authorization matrix | `AuthorizationMatrixTests` (Portal/Tickets/SLA/Admin separation) |
| Request lifecycle | `TicketLifecycleTests`, `TicketOperationsSmokeTests` |
| SLA / escalation | `SlaCalculatorTests`, `EskalasyonSmokeTests` |
| ISO NC / survey / KB | `NonconformityFlowTests`, `SurveySmokeTests`, `KnowledgeSmokeTests` |
| Report / CSV | `ReportCsvTests`, `ManagementReviewTests` |
| Upload Retention | `AttachmentSmokeTests` E06/E07 |
| Chatbot | `ChatbotTests`, `ChatbotFlowTests`, `docs/reports/chatbot-answer-quality.md` |
| CSRF / XSS / headers | `AntiforgeryCoverageTests`, `GuvenlikTaramasiTests` |

> Last run: **1266** tests in the automated suite — 1261 passed, **0 failed**, 5 skipped (only the SQL Server performance measurements that run with `SERVICEDESK_PERF=1`). Environment: macOS, .NET 10.0, 3 December 2026. Run `dotnet test` for the current number.

## 4. Validation summary

| Source | Result |
|---|---|
| `docs/test/uat-acceptance-test.md` | **96 / 96 passed** (19 after fixes) |
| `docs/qa/README.md` | QA week tasks delivered; findings closed |
| `docs/qa/smoke-tests.md` | Sign-in, queue, approval, escalation, catalog, notification smokes |
| `docs/presentation/management-review-demo.md` | cl. 9.3 demo scenario |
| `docs/presentation/e2e-presentation-checklist.md` | Presentation E2E checklist |

## 5. Known limitations (accepted)

Simulation: SMS/WhatsApp, antivirus Logging stub. No SSO/AD and no CMDB. The chatbot needs an API key for a production LLM. These are recorded as out of scope in the UAT/README; they do not count as V&V failures.

## 6. Conclusion

The system has been verified for the defined FR/NFR set and validated with UAT. V&V is **approved** for delivery. Regression: `qa-check` + the relevant UAT rows after every change.
