# Doğrulama ve geçerleme (V&V) raporu — IEEE 1012 tarzı

**Ürün:** ServiceDesk (SDS-07)  
**Kapsam:** Sprint 1–4 final teslim  
**Sonuç:** Doğrulama ve geçerleme **kabul** (otomatik testler yeşil; UAT 96/96 geçti)

---

## 1. Amaç

Gereksinimlerin (RTM: `docs/standartlar/rtm-final.md`) kodda karşılandığını (doğrulama) ve paydaş kabul senaryolarının sağlandığını (geçerleme) kaydetmek.

## 2. Strateji

| Seviye | Yöntem | Araç / belge |
|---|---|---|
| Birim | xUnit, saf kural sınıfları | `ServiceDesk.Tests` (SLA, workflow, chatbot sahte LLM, anonimleştirme…) |
| Entegrasyon | `WebApplicationFactory` + bellek SQLite | `ServiceDesk.Tests/Integration/*` |
| Smoke | Kritik uçtan uca akışlar | `docs/qa/smoke-testleri.md` + karşılık test sınıfları |
| Güvenlik | OWASP odaklı otomatik + inceleme | `GuvenlikTaramasiTests`, `docs/qa/guvenlik-incelemesi.md` |
| Performans | 1000 talep seed ölçümü | `docs/raporlar/performans-raporu.md` |
| UAT / kabul | Rol bazlı manuel + otomatik eşleme | `docs/test/uat-kabul-testi.md` |
| Canlı hazırlık | Checklist + Production testleri | `docs/kilavuzlar/canliya-cikis-kontrol-listesi.md`, `CanliOrtamTests` |

Tek komut paket: `ServiceDesk/qa-kontrol.bat` | `./qa-kontrol.sh`  
(derleme → test → NuGet tarama → migration zinciri → `/health`)

## 3. Doğrulama özeti (Verification)

| Alan | Kanıt |
|---|---|
| Auth / OTP / oturum | `LoginOtpFlowTests`, `GirisVeOturumSmokeTests` |
| Yetki matrisi | `AuthorizationMatrixTests` (Portal/Tickets/SLA/Admin ayrımı) |
| Talep yaşam döngüsü | `TicketLifecycleTests`, `TicketOperationsSmokeTests` |
| SLA / eskalasyon | `SlaCalculatorTests`, `EskalasyonSmokeTests` |
| ISO NC / anket / KB | `NonconformityFlowTests`, `SurveySmokeTests`, `KnowledgeSmokeTests` |
| Rapor / CSV | `ReportCsvTests`, `ManagementReviewTests` |
| Upload Retention | `AttachmentSmokeTests` E06/E07 |
| Chatbot | `ChatbotTests`, `ChatbotFlowTests`, `docs/raporlar/chatbot-cevap-kalitesi.md` |
| CSRF / XSS / başlıklar | `AntiforgeryCoverageTests`, `GuvenlikTaramasiTests` |

> Son koşu: otomatik pakette **1263** test — 1258 geçti, **0 başarısız**, 5 atlandı (yalnızca `SERVICEDESK_PERF=1` ile koşan SQL Server performans ölçümleri). Ortam: macOS, .NET 10.0, 3 Aralık 2026. Güncel sayı için `dotnet test` çalıştırın.

## 4. Geçerleme özeti (Validation)

| Kaynak | Sonuç |
|---|---|
| `docs/test/uat-kabul-testi.md` | **96 / 96 geçti** (19’u düzeltme sonrası) |
| `docs/qa/README.md` | QA haftası görevleri teslim; bulgular kapatıldı |
| `docs/qa/smoke-testleri.md` | Giriş, kuyruk, onay, eskalasyon, katalog, bildirim smoke’ları |
| `docs/sunum/yonetim-gozden-gecirme-demo.md` | md. 9.3 demo senaryosu |
| `docs/sunum/e2e-sunum-checklist.md` | Sunum E2E kontrol listesi |

## 5. Bilinen kısıtlar (kabul ile)

Simülasyon: SMS/WhatsApp, antivirüs Logging stub. SSO/AD ve CMDB yok. Chatbot üretim LLM için API anahtarı gerekir. Bunlar kapsam dışı olarak UAT/README’de kayıtlıdır; V&V başarısızlığı sayılmaz.

## 6. Sonuç

Sistem, tanımlı FR/NFR seti için doğrulanmış ve UAT ile geçerlemiştir. Teslim için V&V **onaylı**dır. Regresyon: her değişiklikten sonra `qa-kontrol` + ilgili UAT satırları.
