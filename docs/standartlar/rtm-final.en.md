# Requirements traceability matrix (RTM) — final

High level: functional (FR) / non-functional (NFR) ↔ code ↔ test. Detailed UAT rows: `docs/test/uat-kabul-testi.en.md`.

| ID | Requirement | Code (summary) | Test / evidence |
|---|---|---|---|
| **FR-AUTH-01** | Email+password sign-in | `AccountController` | `LoginOtpFlowTests`, UAT G-* |
| **FR-AUTH-02** | Multi-channel OTP verification | `AccountController`, messaging stub | `GirisVeOturumSmokeTests`, `OtpGonderimSiniriTests` |
| **FR-AUTH-03** | Role-based access (User/Agent/Admin) | `AuthorizeRoleAttribute` | `AuthorizationMatrixTests`, `AuthorizationCoverageTests` |
| **FR-AUTH-04** | Session times / lockout | `Auth` settings, session | `MutlakOturumSuresiTests`, UAT G-* |
| **FR-TKT-01** | Portal request creation + attachment | `PortalController`, `FileStorage` | `PortalSmokeTests`, `AttachmentSmokeTests` |
| **FR-TKT-02** | Request lifecycle / status | `TicketsController`, `TicketWorkflow` | `TicketLifecycleTests`, `TicketWorkflowTests` |
| **FR-TKT-03** | Assignment + bulk assignment + workload | `BulkAssign`, `AgentWorkloadRanking` | `AgentWorkloadRankingTests`, `TicketOperationsSmokeTests` |
| **FR-TKT-04** | Soft-delete archive | `Tickets/Archived` | `TicketArchiveHistoryTests`, UAT Y-16 |
| **FR-TKT-05** | Change + approval chain | `ApprovalsController`, `ApprovalPolicy` | `ApprovalPolicyTests`, UAT D-15 |
| **FR-SLA-01** | Priority-based SLA + business hours | `SlaCalculator`, `SlaPolicy`, `BusinessCalendar` | `SlaCalculatorTests`, `WorkflowSlaTests` |
| **FR-SLA-02** | SLA monitoring / escalation | `SlaMonitorService`, `EscalationRules` | `EskalasyonSmokeTests` |
| **FR-SLA-03** | SLA policy / calendar management | `SlaPoliciesController`, `SlaCalendarsController` | `AuthorizationMatrixTests`, Admin smoke |
| **FR-CAT-01** | Category / department / team catalog | `CatalogController`, `CatalogRules` | `KatalogSmokeTests`, `CatalogRulesTests` |
| **FR-ISO-01** | Nonconformity (NC) process | `NonconformitiesController` | `NonconformityFlowTests`, `NonconformityClosureTests` |
| **FR-ISO-02** | Automatic NC (SLA / CSAT) | NC policies + monitor | `AutoNonconformityTests` |
| **FR-ISO-03** | Satisfaction survey / CSAT | `SurveysController`, Survey* | `SurveySmokeTests`, `SurveyPolicyTests` |
| **FR-ISO-04** | Knowledge base + versions | `KnowledgeController` | `KnowledgeSmokeTests`, `KnowledgePublishingTests` |
| **FR-ISO-05** | Management review (9.3) | `Reports/ManagementReview` | `ManagementReviewTests`, `ReportCsvTests` |
| **FR-RPT-01** | Escalation / NC / effort / department SLA CSV | `ReportsController` | `ReportCsvTests`, `DepartmentSlaComplianceTests`, `ListCsvFilterTests` |
| **FR-RPT-02** | Dashboard KPI | `DashboardController`, KPI services | `KpiDashboardConsistencyTests` |
| **FR-SEC-01** | Antiforgery / CSRF | MVC + JSON rules | `AntiforgeryCoverageTests` |
| **FR-SEC-02** | Security headers / XSS | `SecurityHeaders`, `ui-actions.js` | `GuvenlikTaramasiTests`, `docs/qa/guvenlik-incelemesi.en.md` |
| **FR-SEC-03** | KVKK anonymization / PII masking | `UserAnonymization`, `PiiMasker` | `UserAnonymizationTests`, `UserLifecycleTests` |
| **FR-SEC-04** | Audit log | `Audit` controller + `AuditService` | `CriticalAuditTests`, `AdminCriticalAuditTests` |
| **FR-BOT-01** | Chatbot RAG + unanswered questions | `ChatbotController`, `Services/Chatbot/` | `ChatbotTests`, `ChatbotFlowTests` |
| **FR-UPL-01** | Upload validation + Retention/Orphan | `UploadPolicy`, `AttachmentRetentionService` | `UploadPolicyTests`, `AttachmentSmokeTests` E06/E07 |
| **NFR-PERF-01** | List performance / indexes | EF indexes, pagination | `ListPerformanceTests`, `docs/raporlar/performans-raporu.en.md` |
| **NFR-REL-01** | `/health`, Production readiness | `HealthEndpoint`, `ProductionReadiness` | `HealthUcuTests`, `CanliOrtamTests` |
| **NFR-OPS-01** | Cross-platform setup | `kurulum.*`, Docker compose | README verification table |
| **NFR-QA-01** | Automated regression suite | `ServiceDesk.Tests` | `qa-kontrol.*`, UAT 96/96 |
| **NFR-UX-01** | Turkish / English interface, readable light / dark themes | `wwwroot/js/i18n.js`, `wwwroot/i18n/en.json`, `theme.css` | Manual run `docs/test/uat-manuel-kosu-macos.en.md` (B-05, English-mode crawl) |

## Out of scope (deliberate)

SSO/AD, real SMS/WhatsApp, CMDB, a real antivirus engine, chatbot without a production LLM key.
