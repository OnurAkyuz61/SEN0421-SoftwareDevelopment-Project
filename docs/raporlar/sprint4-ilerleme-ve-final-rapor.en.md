# Sprint 4 progress and final project report

**Course:** SEN0421 · **Project:** ServiceDesk (SDS-07) · **Term:** 2026–2027 Fall  
**Status:** Sprints 1–4 completed · **ready for delivery**

---

## 1. Sprint 4 goals and outputs

| Goal | Output | Status |
|---|---|---|
| SLA management interface | `/SlaPolicies`, `/SlaCalendars` | Done |
| Operational support tools | Bulk assignment, workload ranking | Done |
| Reporting | Department SLA, effort, KB usage, cl. 9.3 CSV | Done |
| Record retention | Retention + OrphanScan | Done |
| KVKK | User anonymization | Done |
| Quality / security | QA week, CSP, UAT closure | Done |
| Delivery documents | `docs/` Sprint 4 package + README update (Turkish and English) | Done |
| Interface language | Turkish / English switch (TR / EN) | Done |

## 2. Accumulation from previous sprints

- S1: skeleton, portal/request, seed SLA  
- S2: OTP, SLA monitor, approval, catalog, archive  
- S3: NC, survey, KB, chatbot RAG, management review  
- S4: operations UI, compliance, QA/UAT, documentation

Details: `docs/raporlar/surum-notlari-sprint1-4.en.md`

## 3. Architecture summary

Layered MVC monolith; background jobs (SLA, Retention, Orphan, digest, message queue); optional SMTP and LLM. Design: `docs/standartlar/ieee-1016-tasarim.en.md`.

## 4. Quality metrics

| Metric | Value / reference |
|---|---|
| UAT | 96/96 passed — `docs/test/uat-kabul-testi.en.md` |
| Automated tests | `ServiceDesk.Tests`: 1263 tests — 1258 passed, 0 failed, 5 skipped (SQL Server performance measurements) |
| QA package | `qa-kontrol.*` + `docs/qa/` |
| Performance | 1000-request measurement — `docs/raporlar/performans-raporu.en.md` |
| V&V | `docs/standartlar/ieee-1012-vv-raporu.en.md` — accepted |

## 5. ISO 9001 mapping (summary)

| Clause | Implementation |
|---|---|
| 7.5 Documented information | Audit, Retention disposal |
| 8.5 / service | Request lifecycle, SLA |
| 9.1 Monitoring | Dashboard KPI, survey |
| 9.3 Management review | `/Reports/ManagementReview` |
| 10.2 Nonconformity | NC process + automatic record |
| 10.3 Continual improvement | Unanswered chatbot question → article |

## 6. Effort

Team effort is tracked in the Google Sheets Task Manager (link in the root README); the combined assessment of the four sprints is in the sheet's **General Assessment** tab. It is summarized in the presentation slides: `docs/sunum/sunum-slaytlari.en.md`.

| Sprint | Date range | Tasks | Effort (hours) | Completed on time |
|---|---|---|---|---|
| Sprint 1 | 09.10.2026 – 23.10.2026 | 92 | 92 | 78.3% |
| Sprint 2 | 26.10.2026 – 06.11.2026 | 40 | 40 | 100% |
| Sprint 3 | 09.11.2026 – 20.11.2026 | 120 | 277 | 100% |
| Sprint 4 | 23.11.2026 – 04.12.2026 | 116 | 298 | 100% |
| **Total** | | **368** | **707** | **94.6%** |

| Team member | Tasks | Effort (hours) | Effort share |
|---|---|---|---|
| Emirhan Mollahüseyinoğlu | 84 | 179 | 25.3% |
| Onur Akyüz | 92 | 174 | 24.6% |
| Rana Neslihan Kurt | 91 | 174 | 24.6% |
| Zeynep Avcı | 101 | 180 | 25.5% |

All tasks were closed as Done. Effort was distributed equally across the four members; task counts vary more because task sizes differ.

## 7. Limitations and next work (left out of scope)

- SSO / Active Directory  
- Real SMS / WhatsApp provider  
- CMDB  
- Real antivirus engine (currently a Logging stub)  
- The production LLM key for the chatbot is provided by the organization  

## 8. Delivery inventory

Source: `ServiceDesk/` · Tests: `ServiceDesk.Tests/` · Documents: `docs/` (including this package) · Setup: `kurulum.bat` / `kurulum.sh` · Verification: `/health`

## 9. Conclusion

The project delivers the service desk processes defined in the course scope in working condition; it has been verified with automated tests and UAT. Sprint 4 completed the management/operations screens and the delivery documentation.
