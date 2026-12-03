# Sunum senaryosu (8–10 dk)

Sabit ekran sırası. Önce: `demo-sifirla` + `dotnet run`. Hesaplar: user → agent → admin (veya DevLogin).

| Dk | Ekran | Ne göster / söyle |
|---|---|---|
| 0:00–0:45 | `/Account/Login` | Problem: dağınık IT talepleri, SLA takipsizliği. Çözüm: ISO 9001 süreçli servis masası. E-posta+şifre → OTP kanalı → demo kod. |
| 0:45–2:00 | `/Portal` → Create | User: incident aç, kategori/öncelik, **ek yükle**. “Son kullanıcı tek yerden talep + kanıt.” |
| 2:00–3:30 | `/Tickets` → atama | Agent: kuyruk, filtre. Atamada **iş yükü sıralaması**; isteğe bağlı toplu atama. Durumu çözüldü yap. |
| 3:30–4:15 | Portal anket + `/Surveys` | User anketi doldurur; CSAT kalite girdisi (md. 9.1). |
| 4:15–5:15 | `/Dashboard` | KPI: açık talep, SLA ihlali, uyum, MTTR, CSAT. “Yönetim tek bakışta.” |
| 5:15–6:30 | `/SlaPolicies` → `/SlaCalendars` → NC | Politika + mesai takvimi. `/Nonconformities`: ihlal → uygunsuzluk (md. 10.2). |
| 6:30–8:00 | `/Reports/ManagementReview` | md. 9.3 paketi: göstergeler, NC, anket, bilgi bankası, depolama. **CSV indir**. (Ayrıntı: `yonetim-gozden-gecirme-demo.md`) |
| 8:00–9:00 | Chatbot + `/Audit` | RAG asistanı (makale kaynağı). Denetim: kim ne yaptı. KVKK anonimleştirme kısaca (`/Users`). |
| 9:00–10:00 | Kapanış | Kısıtlar: SSO/AD yok; SMS/WhatsApp simülasyon; antivirüs stub; chatbot üretimde API anahtarı. Canlı checklist + test/UAT referansı. |

## Hazırlık kontrolü

- [ ] Seed veri dolu (gerekirse `demo-sifirla.sh 300`)
- [ ] Demo OTP ekranda görünüyor (Development)
- [ ] En az bir SLA ihlali / NC seed’de var
- [ ] Chatbot Logging modunda cevap veriyor

## Alternatif kısaltma (6 dk)

Login OTP → Portal create+ek → Agent ata/çöz → Dashboard → ManagementReview CSV → kısıtlar.
