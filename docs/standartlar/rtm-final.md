# Gereksinim izlenebilirlik matrisi (RTM) — final

Yüksek düzey: işlevsel (FR) / işlevsel olmayan (NFR) ↔ kod ↔ test. Detaylı UAT satırları: `docs/test/uat-kabul-testi.md`.

| ID | Gereksinim | Kod (özet) | Test / kanıt |
|---|---|---|---|
| **FR-AUTH-01** | E-posta+şifre girişi | `AccountController` | `LoginOtpFlowTests`, UAT G-* |
| **FR-AUTH-02** | OTP çok kanallı doğrulama | `AccountController`, messaging stub | `GirisVeOturumSmokeTests`, `OtpGonderimSiniriTests` |
| **FR-AUTH-03** | Rol bazlı erişim (User/Agent/Admin) | `AuthorizeRoleAttribute` | `AuthorizationMatrixTests`, `AuthorizationCoverageTests` |
| **FR-AUTH-04** | Oturum süreleri / kilit | `Auth` ayarları, session | `MutlakOturumSuresiTests`, UAT G-* |
| **FR-TKT-01** | Portal talep oluşturma + ek | `PortalController`, `FileStorage` | `PortalSmokeTests`, `AttachmentSmokeTests` |
| **FR-TKT-02** | Talep yaşam döngüsü / durum | `TicketsController`, `TicketWorkflow` | `TicketLifecycleTests`, `TicketWorkflowTests` |
| **FR-TKT-03** | Atama + toplu atama + iş yükü | `BulkAssign`, `AgentWorkloadRanking` | `AgentWorkloadRankingTests`, `TicketOperationsSmokeTests` |
| **FR-TKT-04** | Soft-delete arşiv | `Tickets/Archived` | `TicketArchiveHistoryTests`, UAT Y-16 |
| **FR-TKT-05** | Değişiklik + onay zinciri | `ApprovalsController`, `ApprovalPolicy` | `ApprovalPolicyTests`, UAT D-15 |
| **FR-SLA-01** | Öncelik bazlı SLA + mesai | `SlaCalculator`, `SlaPolicy`, `BusinessCalendar` | `SlaCalculatorTests`, `WorkflowSlaTests` |
| **FR-SLA-02** | SLA izleme / eskalasyon | `SlaMonitorService`, `EscalationRules` | `EskalasyonSmokeTests` |
| **FR-SLA-03** | SLA politika / takvim yönetimi | `SlaPoliciesController`, `SlaCalendarsController` | `AuthorizationMatrixTests`, Admin smoke |
| **FR-CAT-01** | Kategori / birim / ekip kataloğu | `CatalogController`, `CatalogRules` | `KatalogSmokeTests`, `CatalogRulesTests` |
| **FR-ISO-01** | Uygunsuzluk (NC) süreci | `NonconformitiesController` | `NonconformityFlowTests`, `NonconformityClosureTests` |
| **FR-ISO-02** | Otomatik NC (SLA / CSAT) | NC politikaları + monitor | `AutoNonconformityTests` |
| **FR-ISO-03** | Memnuniyet anketi / CSAT | `SurveysController`, Survey* | `SurveySmokeTests`, `SurveyPolicyTests` |
| **FR-ISO-04** | Bilgi bankası + sürüm | `KnowledgeController` | `KnowledgeSmokeTests`, `KnowledgePublishingTests` |
| **FR-ISO-05** | Yönetim gözden geçirme (9.3) | `Reports/ManagementReview` | `ManagementReviewTests`, `ReportCsvTests` |
| **FR-RPT-01** | Eskalasyon / NC / efor / birim SLA CSV | `ReportsController` | `ReportCsvTests`, `DepartmentSlaComplianceTests`, `ListCsvFilterTests` |
| **FR-RPT-02** | Dashboard KPI | `DashboardController`, KPI servisleri | `KpiDashboardConsistencyTests` |
| **FR-SEC-01** | Antiforgery / CSRF | MVC + JSON kuralları | `AntiforgeryCoverageTests` |
| **FR-SEC-02** | Güvenlik başlıkları / XSS | `SecurityHeaders`, `ui-actions.js` | `GuvenlikTaramasiTests`, `docs/qa/guvenlik-incelemesi.md` |
| **FR-SEC-03** | KVKK anonimleştirme / PII maske | `UserAnonymization`, `PiiMasker` | `UserAnonymizationTests`, `UserLifecycleTests` |
| **FR-SEC-04** | Denetim kaydı | `Audit` controller + `AuditService` | `CriticalAuditTests`, `AdminCriticalAuditTests` |
| **FR-BOT-01** | Chatbot RAG + cevapsız sorular | `ChatbotController`, `Services/Chatbot/` | `ChatbotTests`, `ChatbotFlowTests` |
| **FR-UPL-01** | Upload doğrulama + Retention/Orphan | `UploadPolicy`, `AttachmentRetentionService` | `UploadPolicyTests`, `AttachmentSmokeTests` E06/E07 |
| **NFR-PERF-01** | Liste performansı / indeksler | EF indeksleri, sayfalama | `ListPerformanceTests`, `docs/raporlar/performans-raporu.md` |
| **NFR-REL-01** | `/health`, Production readiness | `HealthEndpoint`, `ProductionReadiness` | `HealthUcuTests`, `CanliOrtamTests` |
| **NFR-OPS-01** | Cross-platform kurulum | `kurulum.*`, Docker compose | README doğrulama tablosu |
| **NFR-QA-01** | Otomatik regresyon paketi | `ServiceDesk.Tests` | `qa-kontrol.*`, UAT 96/96 |
| **NFR-UX-01** | Türkçe / İngilizce arayüz, okunur açık / koyu tema | `wwwroot/js/i18n.js`, `wwwroot/i18n/en.json`, `theme.css` | Manuel koşu `docs/test/uat-manuel-kosu-macos.md` (B-05, İngilizce mod taraması) |

## Kapsam dışı (bilinçli)

SSO/AD, gerçek SMS/WhatsApp, CMDB, gerçek antivirüs motoru, üretim LLM anahtarsız chatbot.
