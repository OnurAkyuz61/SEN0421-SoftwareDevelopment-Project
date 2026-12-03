# Email (SMTP) and simulation components

## Scope statement — used as-is in the README and the presentation

> **Out of scope — simulation:** SMS, WhatsApp and antivirus scanning are not connected to a real provider in this project. The message to be sent / the file to be scanned is written to the application log; in the Development environment the OTP code is shown on screen as a "Demo code". The interfaces (`ISmsSender`, `IWhatsAppSender`, `IAttachmentScanner`) are ready for connecting a real provider: only the registration line in `Program.cs` and the `Provider` value in `appsettings.json` change. **Email**, on the other hand, can send through real SMTP (`Messaging:Email:Mode = Smtp`); by default it writes to the log.

| Component | Default | Real mode | Setting |
|---|---|---|---|
| Email | `Logging` (writes to the log) | `Smtp`: **works**, see below | `Messaging:Email:Mode` |
| SMS (OTP + notification) | `Logging` | No provider connected: **out of scope** | `Messaging:Sms:Provider` |
| WhatsApp (OTP) | `Logging` | No provider connected: **out of scope** | `Messaging:WhatsApp:Provider` |
| Antivirus | `Logging` (treats every file as "clean") | No provider connected: **out of scope** | `Uploads:Scanner:Provider` |
| Chatbot | `Logging` (development provider, no real AI) | `OpenAI` + `Chatbot__ApiKey` | `Chatbot:Provider` |

One sentence for the presentation slide: *"SMS / WhatsApp / antivirus are simulated (out of scope); their interfaces are ready, and a real provider is connected with a one-line registration. Email works with real SMTP."*

> Email and SMS texts are in Turkish; the TR / EN switch only changes the web interface.

## Difference between Mode = Logging and Mode = Smtp

| | `Logging` | `Smtp` |
|---|---|---|
| Registration (`Program.cs`) | `LoggingEmailSender` | `SmtpEmailSender` |
| What happens | Subject + text are written to the log (`Logs/…log` and console) | Sent to the SMTP server |
| Queue | The record becomes "sent" | On error it is **retried**: 60 s, 2 min, 4 min … at most 5 attempts, then "Failed" |
| When | Development, demo | Production, real sending test |

### appsettings example (Smtp)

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

The user name and password are **not written** to the file (see the [go-live checklist](canliya-cikis-kontrol-listesi.en.md#4-secret-management)):

```bash
dotnet user-secrets set "Messaging:Email:Smtp:UserName" "..."
dotnet user-secrets set "Messaging:Email:Smtp:Password" "..."
```

## Real sending test with a test SMTP server (10 min)

No real mailbox is needed. **Mailpit** captures every incoming email and shows it in a web interface.

```bash
docker run -d --name mailpit -p 1025:1025 -p 8025:8025 axllent/mailpit
```
(Without Docker: the [Papercut-SMTP](https://github.com/ChangemakerStudios/Papercut-SMTP) Windows application, same ports.)

Temporarily in `appsettings.Development.json`:

```json
"Messaging": { "Email": { "Mode": "Smtp", "Smtp": { "Host": "localhost", "Port": 1025, "EnableSsl": false } } }
```

1. `dotnet run` → **Profile → Notification preferences**: email on for "New comment".
2. With another account, write a comment on that user's request.
3. http://localhost:8025 → the email should appear (subject, request link, Turkish characters).
4. **Retry:** stop Mailpit (`docker stop mailpit`) → trigger a new notification → Admin → **Email / SMS queue → Retrying** list should show it with the error text → `docker start mailpit` → it should move to "Sent" within ~1-2 min at the latest.
5. **Failed + manual requeue:** with Mailpit off, when 5 attempts are used up the record drops to "Failed" → "Retry" → sent while Mailpit is on.

The same flow is also tested automatically: `MesajKuyruguSmokeTests` (with a broken fake SMTP server).
