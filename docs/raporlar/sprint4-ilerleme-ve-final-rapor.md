# Sprint 4 ilerleme ve final proje raporu

**Ders:** SEN0421 · **Proje:** ServiceDesk (SDS-07) · **Dönem:** 2026–2027 Güz  
**Durum:** Sprint 1–4 tamamlandı · **teslime hazır**

---

## 1. Sprint 4 hedefleri ve çıktılar

| Hedef | Çıktı | Durum |
|---|---|---|
| SLA yönetim arayüzü | `/SlaPolicies`, `/SlaCalendars` | Tamam |
| Operasyonel destek araçları | Toplu atama, iş yükü sıralaması | Tamam |
| Raporlama | Birim SLA, efor, KB kullanımı, md. 9.3 CSV | Tamam |
| Kayıt saklama | Retention + OrphanScan | Tamam |
| KVKK | Kullanıcı anonimleştirme | Tamam |
| Kalite / güvenlik | QA haftası, CSP, UAT kapanışı | Tamam |
| Teslim belgeleri | `docs/` Sprint 4 paketi + README güncellemesi (Türkçe ve İngilizce) | Tamam |
| Arayüz dili | Türkçe / İngilizce düğmesi (TR / EN) | Tamam |

## 2. Önceki sprintlerden birikim

- S1: iskelet, portal/talep, seed SLA  
- S2: OTP, SLA monitor, onay, katalog, arşiv  
- S3: NC, anket, KB, chatbot RAG, yönetim gözden geçirme  
- S4: operasyon UI, uyumluluk, QA/UAT, dokümantasyon

Ayrıntı: `docs/raporlar/surum-notlari-sprint1-4.md`

## 3. Mimari özet

MVC katmanlı monolit; arka plan job’lar (SLA, Retention, Orphan, digest, mesaj kuyruğu); isteğe bağlı SMTP ve LLM. Tasarım: `docs/standartlar/ieee-1016-tasarim.md`.

## 4. Kalite metrikleri

| Metrik | Değer / referans |
|---|---|
| UAT | 96/96 geçti — `docs/test/uat-kabul-testi.md` |
| Otomatik test | `ServiceDesk.Tests`: 1263 test — 1258 geçti, 0 başarısız, 5 atlandı (SQL Server performans ölçümleri) |
| QA paketi | `qa-kontrol.*` + `docs/qa/` |
| Performans | 1000 talep ölçümü — `docs/raporlar/performans-raporu.md` |
| V&V | `docs/standartlar/ieee-1012-vv-raporu.md` — kabul |

## 5. ISO 9001 eşlemesi (özet)

| Madde | Uygulama |
|---|---|
| 7.5 Belgelendirilmiş bilgi | Denetim, Retention elden çıkarma |
| 8.5 / hizmet | Talep yaşam döngüsü, SLA |
| 9.1 İzleme | Dashboard KPI, anket |
| 9.3 Yönetimin gözden geçirmesi | `/Reports/ManagementReview` |
| 10.2 Uygunsuzluk | NC süreci + otomatik kayıt |
| 10.3 Sürekli iyileştirme | Cevapsız chatbot → makale |

## 6. Efor

Takım eforu Google Sheets Task Manager’da izlenir (kök README bağlantısı); dört sprintin toplu değerlendirmesi tablonun **General Assessment** sekmesindedir. Sunum slaytlarında özetlenir: `docs/sunum/sunum-slaytlari.md`.

| Sprint | Tarih aralığı | Görev | Efor (saat) | Zamanında tamamlanan |
|---|---|---|---|---|
| Sprint 1 | 09.10.2026 – 23.10.2026 | 92 | 92 | %78,3 |
| Sprint 2 | 26.10.2026 – 06.11.2026 | 40 | 40 | %100 |
| Sprint 3 | 09.11.2026 – 20.11.2026 | 120 | 277 | %100 |
| Sprint 4 | 23.11.2026 – 04.12.2026 | 116 | 298 | %100 |
| **Toplam** | | **368** | **707** | **%94,6** |

| Ekip üyesi | Görev | Efor (saat) | Efor payı |
|---|---|---|---|
| Emirhan Mollahüseyinoğlu | 84 | 179 | %25,3 |
| Onur Akyüz | 92 | 174 | %24,6 |
| Rana Neslihan Kurt | 91 | 174 | %24,6 |
| Zeynep Avcı | 101 | 180 | %25,5 |

Bütün görevler Done durumunda kapandı. Efor dört üyeye eşit dağıldı; görev sayıları görev büyüklüğü farklı olduğu için daha çok değişiyor.

## 7. Kısıtlar ve sonraki iş (kapsam dışı bırakılanlar)

- SSO / Active Directory  
- Gerçek SMS / WhatsApp sağlayıcısı  
- CMDB  
- Gerçek antivirüs motoru (şu an Logging stub)  
- Chatbot üretim LLM anahtarı kurum tarafından verilir  

## 8. Teslim envanteri

Kaynak: `ServiceDesk/` · Test: `ServiceDesk.Tests/` · Belgeler: `docs/` (bu paket dahil) · Kurulum: `kurulum.bat` / `kurulum.sh` · Doğrulama: `/health`

## 9. Sonuç

Proje, ders kapsamında tanımlanan servis masası süreçlerini çalışır durumda sunar; otomatik test ve UAT ile doğrulanmıştır. Sprint 4 ile yönetim/operasyon ekranları ve teslim dokümantasyonu tamamlanmıştır.
