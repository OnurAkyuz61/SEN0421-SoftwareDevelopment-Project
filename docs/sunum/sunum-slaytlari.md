# Sunum slayt taslağı — ServiceDesk (SDS-07)

Kısa metinler; slayt başına bir fikir. Demo akışı: `docs/sunum/sunum-senaryosu.md`.

---

### 1. Kapak
**ServiceDesk** — ISO 9001 odaklı IT Servis Masası  
SEN0421 · İstanbul Kültür Üniversitesi · Sprint 1–4 final

### 2. Problem
- Talepler dağınık; SLA ve eskalasyon izlenmiyor  
- Memnuniyet / uygunsuzluk ölçümü yok  
- Yönetim için tek dönemsel kalite paketi eksik  

### 3. Çözüm
Tek uygulama: portal + destek paneli + yönetici  
Incident/Change · SLA · NC · anket · rapor · denetim

### 4. ISO 9001 eşlemesi
| Madde | Ekran / özellik |
|---|---|
| 8.x Hizmet | Talep yaşam döngüsü |
| 9.1 | KPI + CSAT |
| 9.3 | Yönetim gözden geçirme |
| 10.2 | Uygunsuzluk |
| 10.3 | KB + chatbot cevapsız sorular |
| 7.5.3 | Retention / denetim |

### 5. Mimari
.NET 10 LTS · ASP.NET Core MVC · EF Core · SQL Server  
Katmanlar: Views → Controllers → Services → Data  
Arka plan: SLA monitor, Retention, mesaj kuyruğu  
İsteğe bağlı: SMTP, OpenAI uyumlu LLM

### 6. Roller
User → Portal · Agent → kuyruk/atama · Admin → politika/katalog/denetim

### 7. Demo akışı (sabit sıra)
Login OTP → Portal talep+ek → Agent ata/çöz → Anket → Dashboard → SLA/NC → ManagementReview CSV → Audit

### 8. Öne çıkan Sprint 4
SLA UI · mesai takvimleri · toplu atama · iş yükü · birim SLA raporu · KVKK anonimleştirme · Retention · chatbot

### 9. Kalite kanıtı
UAT 96/96 · otomatik test paketi · QA haftası · `/health` · canlı checklist

### 10. Efor
Sheets Task Manager (BA efor takibi) · General Assessment sekmesi  
4 sprint: iskelet → güvenlik/SLA → ISO+AI → operasyon/teslim  
368 görev · 707 saat · tamamı Done · %94,6 zamanında (gecikmelerin hepsi Sprint 1)  
Kişi başı 174–180 saat (her üye ≈ %25)

### 11. Kısıtlar
SSO/AD yok · SMS/WhatsApp simülasyon · CMDB yok · AV stub · LLM API anahtarı üretimde gerekir

### 12. Kapanış / sorular
Teslime hazır · belgeler `docs/` · repo README
