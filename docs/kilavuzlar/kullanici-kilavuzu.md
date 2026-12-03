# Kullanıcı kılavuzu (1 sayfa)

ServiceDesk — ISO 9001 odaklı IT servis masası. Giriş: e-posta + şifre → OTP (6 haneli kod).

| Rol | Tipik giriş sonrası |
|---|---|
| **Kullanıcı (User)** | `/Portal` |
| **Destek (Agent)** | `/Dashboard` |
| **Yönetici (Admin)** | `/Dashboard` (+ yönetim menüleri) |

---

## Portal (son kullanıcı)

| Ne | Nerede |
|---|---|
| Taleplerim, filtre, takip | `/Portal` |
| Yeni talep + dosya / ekran görüntüsü | `/Portal/Create` |
| Bilgi bankası (yayınlanmış makaleler) | `/Knowledge` |
| Memnuniyet anketi | Çözülen talep detayından |
| Profil, bildirimler | `/Profile`, `/Notifications` |
| Destek asistanı (chatbot) | Sağ alt düğme |

İpucu: Asistan makale önerir veya talep taslağı üretir; talebi siz gönderirsiniz.

---

## Destek paneli (Agent)

| Ne | Nerede |
|---|---|
| KPI özet | `/Dashboard` |
| Talep kuyruğu, filtre, sayfalama, CSV | `/Tickets` |
| Atama (iş yükü sıralaması), durum, yorum | Talep detay / atama ekranı |
| Toplu atama | Liste seçimi → BulkAssign |
| Arşiv (soft-delete) | `/Tickets/Archived` |
| Değişiklik onayları | `/Approvals` |
| Anket sonuçları | `/Surveys` |
| Uygunsuzluklar | `/Nonconformities` |
| Bilgi bankası yazma / cevapsız chatbot soruları | `/Knowledge`, `/Chatbot/Unanswered` |
| Raporlar (SLA birim, eskalasyon, efor, md. 9.3) | `/Reports/...` |

İç notlar yalnızca panelde görünür; portala sızmaz.

---

## Yönetici (Admin)

Destek yetkilerine ek:

| Ne | Nerede |
|---|---|
| Kullanıcı CRUD, davet, CSV içe aktarma | `/Users` |
| KVKK anonimleştirme | Kullanıcı listesi / düzenle → Anonimleştir |
| SLA politikaları (sürüm) | `/SlaPolicies` |
| Mesai takvimleri / tatiller | `/SlaCalendars` |
| Eskalasyon kuralları | `/EscalationRules` |
| Katalog (kategori / birim / ekip) | `/Catalog` |
| Bildirim kuyruğu | `/MessageQueue` |
| Denetim kaydı | `/Audit` |

---

## Ortak

- Oturum: işlem yoksa ~30 dk uyarı; mutlak üst sınır 8 saat (`Auth` ayarları).
- Şifre: en az 8 karakter + büyük/küçük + rakam + özel karakter.
- Destek: Development demo hesapları kök `README.md` içinde.
