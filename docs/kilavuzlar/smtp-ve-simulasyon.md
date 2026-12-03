# E-posta (SMTP) ve simülasyon bileşenleri

## Kapsam beyanı — README ve sunumda aynen kullanılır

> **Kapsam dışı — simülasyon:** SMS, WhatsApp ve antivirüs taraması bu projede gerçek bir sağlayıcıya bağlı değildir. Gönderilecek mesaj / taranacak dosya uygulama günlüğüne yazılır; Development ortamında OTP kodu ekranda "Demo kod" olarak gösterilir. Arayüzler (`ISmsSender`, `IWhatsAppSender`, `IAttachmentScanner`) gerçek sağlayıcıyı bağlamaya hazırdır: yalnızca `Program.cs`'teki kayıt satırı ve `appsettings.json`'daki `Provider` değeri değişir. **E-posta** ise gerçek SMTP ile gönderebilir (`Messaging:Email:Mode = Smtp`); varsayılan olarak günlüğe yazar.

| Bileşen | Varsayılan | Gerçek mod | Ayar |
|---|---|---|---|
| E-posta | `Logging` (günlüğe yazar) | `Smtp`: **çalışır**, aşağıda | `Messaging:Email:Mode` |
| SMS (OTP + bildirim) | `Logging` | Sağlayıcı bağlanmadı: **kapsam dışı** | `Messaging:Sms:Provider` |
| WhatsApp (OTP) | `Logging` | Sağlayıcı bağlanmadı: **kapsam dışı** | `Messaging:WhatsApp:Provider` |
| Antivirüs | `Logging` (her dosyayı "temiz" sayar) | Sağlayıcı bağlanmadı: **kapsam dışı** | `Uploads:Scanner:Provider` |
| Chatbot | `Logging` (geliştirme sağlayıcısı, gerçek yapay zekâ yok) | `OpenAI` + `Chatbot__ApiKey` | `Chatbot:Provider` |

Sunum slaytı için tek cümle: *"SMS / WhatsApp / antivirüs simülasyondur (kapsam dışı); arayüzleri hazır, gerçek sağlayıcı tek satır kayıtla bağlanır. E-posta gerçek SMTP ile çalışır."*

## Mode = Logging ile Mode = Smtp farkı

| | `Logging` | `Smtp` |
|---|---|---|
| Kayıt (`Program.cs`) | `LoggingEmailSender` | `SmtpEmailSender` |
| Ne olur | Konu + metin günlüğe yazılır (`Logs/…log` ve konsol) | SMTP sunucusuna gönderilir |
| Kuyruk | Kayıt "gönderildi" olur | Hata olursa **yeniden denenir**: 60 sn, 2 dk, 4 dk … en fazla 5 deneme, sonra "Başarısız" |
| Ne zaman | Geliştirme, demo | Canlı ortam, gerçek gönderim denemesi |

### appsettings örneği (Smtp)

```json
"Messaging": {
  "Email": {
    "Mode": "Smtp",
    "FromAddress": "servicedesk@kurum.edu.tr",
    "FromName": "ServiceDesk",
    "PublicBaseUrl": "https://servicedesk.kurum.edu.tr",
    "Smtp": { "Host": "smtp.kurum.edu.tr", "Port": 587, "EnableSsl": true, "TimeoutSeconds": 30 }
  }
}
```

Kullanıcı adı ve şifre dosyaya **yazılmaz** (bkz. [canlıya çıkış listesi](canliya-cikis-kontrol-listesi.md#4-gizli-bilgi-yönetimi)):

```bash
dotnet user-secrets set "Messaging:Email:Smtp:UserName" "..."
dotnet user-secrets set "Messaging:Email:Smtp:Password" "..."
```

## Test SMTP sunucusuyla gerçek gönderim denemesi (10 dk)

Gerçek bir posta kutusu gerekmez. **Mailpit** gelen her e-postayı yakalayıp web arayüzünde gösterir.

```bash
docker run -d --name mailpit -p 1025:1025 -p 8025:8025 axllent/mailpit
```
(Docker yoksa: [Papercut-SMTP](https://github.com/ChangemakerStudios/Papercut-SMTP) Windows uygulaması, aynı portlar.)

`appsettings.Development.json`'a geçici olarak:

```json
"Messaging": { "Email": { "Mode": "Smtp", "Smtp": { "Host": "localhost", "Port": 1025, "EnableSsl": false } } }
```

1. `dotnet run` → **Profil → Bildirim tercihleri**: "Yeni yorum" için e-posta açık.
2. Başka bir hesapla o kullanıcının talebine yorum yaz.
3. http://localhost:8025 → e-posta görünmeli (konu, talep bağlantısı, Türkçe karakterler).
4. **Yeniden deneme:** Mailpit'i durdur (`docker stop mailpit`) → yeni bir bildirim tetikle → Yönetim → **E-posta / SMS kuyruğu → Yeniden denenen** listesinde hata metniyle görünmeli → `docker start mailpit` → en geç ~1-2 dk içinde "Gönderilen"e geçmeli.
5. **Başarısız + elle yeniden kuyruk:** Mailpit kapalıyken 5 deneme dolunca kayıt "Başarısız"a düşer → "Yeniden dene" → Mailpit açıkken gönderilir.

Aynı akış otomatik olarak da test ediliyor: `MesajKuyruguSmokeTests` (bozuk SMTP sahte sunucusuyla).
