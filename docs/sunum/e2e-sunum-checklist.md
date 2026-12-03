# Uçtan uca sunum kontrol listesi (manuel E2E)

Sunum öncesi demo verisini sıfırlayın, uygulamayı başlatın, ardından kutuları sırayla işaretleyin.

```bash
cd ServiceDesk/ServiceDesk
./demo-sifirla.sh          # Windows: demo-sifirla.bat
dotnet run
```

| Rol | Hesap | Şifre |
|---|---|---|
| Kullanıcı | `user@servicedesk.local` | `user123` |
| Destek | `agent@servicedesk.local` | `agent123` |
| Yönetici | `admin@servicedesk.local` | `admin123` |

---

## 1. Giriş + OTP

- [ ] `/Account/Login` → kullanıcı e-posta/şifre
- [ ] OTP kanal seçimi (SMS / WhatsApp / E-posta)
- [ ] Development’ta demo kodu ekranda görünür; kod doğrulanır
- [ ] User → `/Portal`; Agent/Admin → `/Dashboard`

## 2. Portal — talep + ek

- [ ] Portal → **Yeni talep** (`/Portal/Create`)
- [ ] Incident seçilir; kategori / öncelik / açıklama doldurulur
- [ ] Dosya veya ekran görüntüsü eklenir (uzantı + boyut kuralı geçer)
- [ ] Talep listesinde görünür; detayda ek indirilebilir

## 3. Destek — atama / çözüm

- [ ] Agent ile giriş; `/Tickets` kuyruğunda yeni talep
- [ ] Atama ekranı: iş yükü sıralaması görünür; kendine veya başka agente ata
- [ ] (İsteğe bağlı) Toplu seçim + **BulkAssign**
- [ ] Durum: İncelemede → Çözüldü; çözüm notu yazılır
- [ ] İç not portalda sızmaz

## 4. Anket

- [ ] User: çözülen talepte memnuniyet anketi linki
- [ ] Anket doldurulur; Admin/Agent → `/Surveys` sonuç görünür

## 5. Dashboard KPI

- [ ] `/Dashboard`: açık talep, SLA ihlali, uyum %, MTTR, CSAT
- [ ] Grafikler seed verisiyle dolu (gerekirse `demo-sifirla` + hacim)

## 6. SLA / uygunsuzluk (NC)

- [ ] Admin: `/SlaPolicies` politika listesi; `/SlaCalendars` mesai takvimi
- [ ] İhlalli talep veya seed NC kaydı → `/Nonconformities`
- [ ] NC detay / kapanış kanıtı (varsa) gösterilir

## 7. Raporlar

- [ ] `/Reports/SlaByDepartment` (+ CSV)
- [ ] `/Reports/Escalations`, `/Reports/Nonconformities`
- [ ] `/Reports/ManagementReview` (md. 9.3) + CSV / yazdır

## 8. Denetim

- [ ] `/Audit` kritik işlemler (giriş, atama, anonimleştirme, ek purge vb.)
- [ ] Filtre / sayfalama çalışır

## Sunum sonrası

- [ ] Demo hesaplarla çıkış yapıldı
- [ ] Canlı ortamda DevLogin kapalı olduğu hatırlatıldı (bkz. `docs/kilavuzlar/canliya-cikis-kontrol-listesi.md`)
