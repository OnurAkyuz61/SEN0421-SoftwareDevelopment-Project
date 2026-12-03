# Sürüm notları — Sprint 1–4

Proje: **ServiceDesk (SDS-07)** · ASP.NET Core 10 MVC (.NET 10 LTS) · ISO 9001 IT servis masası  
Durum: **Sprint 1–4 tamamlandı · teslime hazır**

---

## Sprint 1 — Temel iskelet

- ASP.NET Core 8 MVC + EF Core Code First + LocalDB
- Giriş (e-posta/şifre), roller (User / Agent / Admin)
- Portal talep oluşturma; yönetim talep listesi / detay
- Seed SLA politikaları (Critical 4s … Low 72s)
- Temel entity modeli: Ticket, AppUser, Attachment, SlaPolicy

## Sprint 2 — Güvenlik, SLA, süreç

- OTP (SMS/WhatsApp/e-posta kanalları; simülasyon + demo kod)
- Rol bazlı `AuthorizeRole`; soft-delete arşiv
- SLA hesaplama + `SlaMonitorService` (uyarı, ihlal, eskalasyon)
- Değişiklik yönetimi + çok adımlı onay
- Katalog (kategori / birim / ekip); bildirimler
- Şifre karmaşıklığı, dosya imza doğrulama, eşzamanlı düzenleme (`RowVersion`)
- Sayfalama, profil, şifre sıfırlama

## Sprint 3 — ISO kalite + yapay zekâ + raporlama

- Uygunsuzluk (NC) yaşam döngüsü, otomatik NC (SLA / düşük CSAT)
- Bilgi bankası (yayın, sürüm, geri bildirim)
- Memnuniyet anketleri + CSAT KPI
- Chatbot RAG (`ChatbotController`, Logging / OpenAI uyumlu istemci)
- Yönetim gözden geçirme raporu (md. 9.3) + CSV
- Birim/entegrasyon testleri, WebApplicationFactory

## Sprint 4 — Operasyon, uyumluluk, teslim

- SLA yönetim UI: `/SlaPolicies`, `/SlaCalendars` (mesai / tatil)
- Toplu atama (`BulkAssign`), iş yükü sıralaması (`AgentWorkloadRanking`)
- Birim SLA uyum raporu; personel efor; makale kullanımı raporları
- Uploads Retention + OrphanScan (`AttachmentRetentionService`)
- KVKK kullanıcı anonimleştirme; CSV dışa aktarımlar (formül enjeksiyonu koruması)
- Güvenlik başlıkları (CSP, XFO, nosniff…); QA haftası; UAT 96/96
- .NET 8 → **.NET 10 (LTS)** geçişi (.NET 8 desteği 10 Kasım 2026'da bitti); EF Core / ASP.NET Core paketleri 10.0.14
- macOS/Linux Docker SQL Server yolu; `/health`; canlıya çıkış listesi
- Final teslim belgeleri (`docs/` altında Sprint 4 paketleri), her birinin İngilizce `.en.md` sürümüyle
- Türkçe / İngilizce arayüz düğmesi (TR / EN) ve koyu tema kontrast düzeltmeleri

---

## Bilinen kısıtlar (değişmedi)

- SSO / Active Directory yok
- Gerçek SMS / WhatsApp sağlayıcısı yok (simülasyon)
- CMDB / varlık envanteri yok
- Antivirüs tarayıcı stub (`Uploads:Scanner:Provider = Logging`)
- Üretim LLM için `Chatbot:ApiKey` gerekir

## Doğrulama

```bash
cd ServiceDesk && ./qa-kontrol.sh    # veya qa-kontrol.bat
dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj
```

UAT: `docs/test/uat-kabul-testi.md` · QA: `docs/qa/README.md`
