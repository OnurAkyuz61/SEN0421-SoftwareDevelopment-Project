# Yazılım tasarım belgesi (IEEE 1016 tarzı) — ServiceDesk

**Sistem:** ISO 9001 IT Servis Masası (SDS-07)  
**Teknoloji:** ASP.NET Core 10 MVC (.NET 10 LTS) · EF Core · SQL Server · Bootstrap 5  
**Sürüm:** Sprint 1–4 final

---

## 1. Amaç ve kapsam

Kullanıcıların incident/change talebi açması; destek personelinin atama, SLA ve çözüm yapması; yöneticinin katalog, politika, rapor ve denetim ile ISO 9001 kalite döngüsünü izlemesi.

## 2. Mimari görünümler

### 2.1 Bağlam

```
[Son kullanıcı] ──► Portal MVC
[Destek/Yönetici] ──► Yönetim paneli MVC
         │
         ▼
   ASP.NET Core 10 ──► SQL Server
         │
   BackgroundService: SLA · Retention · Orphan · Digest · Message queue
         │
   Dış: SMTP (opsiyonel) · LLM API (opsiyonel) · SMS/WhatsApp (simülasyon)
```

### 2.2 Katmanlar

| Katman | Sorumluluk |
|---|---|
| `Views/` | Razor UI (Portal / Panel / Auth layout) |
| `Controllers/` | HTTP, yetki, VM bağlama |
| `Services/` | İş kuralları, SLA, upload, chatbot, rapor |
| `Data/` | `AppDbContext`, seed, migration |
| `Models/` | Entity + form VM |
| `Filters/` | Rol / DevelopmentOnly |

### 2.3 Modül ilişkileri (özet)

```mermaid
flowchart LR
  Portal --> Tickets
  Tickets --> SLA[SlaCalculator / Monitor]
  Tickets --> NC[Nonconformities]
  Tickets --> Survey
  Tickets --> Attach[FileStorage / Retention]
  Knowledge --> Chatbot
  Chatbot --> Knowledge
  Reports --> KPI[Dashboard KPI]
  Reports --> NC
  Auth[Account OTP] --> Portal
  Auth --> Dashboard
  Admin[Users Catalog SLA UI Audit] --> Tickets
```

## 3. Veri modeli (ER — özet)

```mermaid
erDiagram
  AppUser ||--o{ Ticket : requester
  AppUser ||--o{ Ticket : assignee
  Ticket ||--o{ Attachment : has
  Ticket ||--o{ TicketComment : has
  Ticket ||--o{ TicketHistory : has
  Ticket }o--|| SlaPolicy : uses
  SlaPolicy }o--o| BusinessCalendar : calendar
  Ticket ||--o| SurveyResponse : csat
  Ticket ||--o{ Nonconformity : may_raise
  Nonconformity ||--o{ NonconformityAttachment : evidence
  Category ||--o{ Ticket : classifies
  Department ||--o{ AppUser : belongs
  Team ||--o{ AppUser : members
  KnowledgeArticle ||--o{ KnowledgeArticleRevision : versions
  AppUser ||--o{ AuditLog : actor
  EscalationRule }o--|| SlaPolicy : triggers_on
```

## 4. Temel tasarım kararları

| Karar | Gerekçe |
|---|---|
| Soft-delete talep/ek | Yanlış silme + denetim izi; Retention ile elden çıkarma |
| Mesai takvimli SLA | İş süresi (7×24 değil) gerçekçi ihlal |
| RAG chatbot | Uydurma azaltma; ISO sürekli iyileştirme (cevapsız soru → makale) |
| Stub messaging / AV | Ders kapsamı; arayüz gerçek sağlayıcıya hazır |
| Cookie session + OTP | SSO yokken ek doğrulama katmanı |

## 5. Güvenlik tasarımı

- Yetki: controller/action `[AuthorizeRole]`
- CSRF: antiforgery (form) / JSON gövde kuralları
- Başlıklar: CSP nonce, X-Frame-Options DENY, nosniff
- Upload: uzantı + içerik imzası; kota; scanner soyutlaması
- KVKK: anonimleştirme, PII maskeleme (chatbot log)

## 6. Dağıtım görünümü

Development: LocalDB (Windows) veya Docker SQL Server (macOS/Linux). Production: `appsettings.Production.json`, DevLogin/seed kapalı, HTTPS/HSTS — `docs/kilavuzlar/canliya-cikis-kontrol-listesi.md`.
