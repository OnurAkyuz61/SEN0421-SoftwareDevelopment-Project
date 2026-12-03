# Uploads/ saklama politikası

ISO 9001 md. 7.5.3 (kayıtların elden çıkarılması) ve KVKK gereği kaldırılan ek dosyaların sonsuz birikmemesi için soft-delete + süre dolunca hard-delete uygulanır.

## Akış özeti

1. **Kaldırma (soft-delete):** Kullanıcı / destek eki kaldırır → `Attachment.IsDeleted = true`, `DeletedAt` yazılır; dosya `Uploads/` içinde kalır (yanlış silme geri alınabilir, denetimde “ne kaldırıldı” görülebilir). İndirme ve listeler kapatılır.
2. **Kalıcı silme (hard-delete):** `AttachmentRetentionService` süresi dolan kayıtları diskten ve tablodan siler; her silme `AuditLogs` → `AttachmentPurged`.
3. **Sahipsiz tarama:** `OrphanAttachmentScanService` `Uploads/` içinde iki ek tablosunda (`Attachments`, `NonconformityAttachment`) kaydı olmayan dosyaları bulur; varsayılan yalnızca rapor eder.

## Yapılandırma (`appsettings.json` → `Uploads`)

### `Retention` → `AttachmentRetentionService`

| Anahtar | Varsayılan | Anlamı |
|---|---|---|
| `Enabled` | `true` | `false` ise temizlik job’ı hiç çalışmaz |
| `Days` | `90` | `DeletedAt` + gün < şimdi → kalıcı sil |
| `SweepMinutes` | `1440` | Tarama aralığı (dakika; varsayılan günde bir) |
| `BatchSize` | `200` | Tur başına en fazla silinen ek |

Örnek (ortam değişkeni):

```bash
Uploads__Retention__Enabled=true
Uploads__Retention__Days=90
```

### `OrphanScan` → `OrphanAttachmentScanService`

| Anahtar | Varsayılan | Anlamı |
|---|---|---|
| `Enabled` | `true` | Tarama açık/kapalı |
| `ScanMinutes` | `1440` | Tarama aralığı |
| `MinAgeMinutes` | `60` | Daha yeni dosyalara dokunulmaz (süregelen yükleme) |
| `DeleteFiles` | `false` | **Kapalı:** yalnızca log raporu. Açmadan önce logları doğrulayın |
| `MaxReported` | `20` | Logda yazılacak dosya adı üst sınırı |

> Soft-delete edilmiş ekler OrphanScan ile silinmez; onları yalnızca Retention temizler.

## Güvenlik kuralları (özet)

- Yalnızca `IsDeleted` ve süresi dolmuş ekler değerlendirilir; kaldırılmamış ekler dokunulmaz.
- Önce disk, sonra kayıt silinir; dosya silinemediyse kayıt korunur (sonraki tur).
- Beklenmeyen `StoredFileName` atlanır (Uploads dışına çıkmama).
- Uygunsuzluk kanıtları “kaydı olan dosya” sayılır; yanlışlıkla sahipsiz silinmez.

## Kod referansları

| Bileşen | Dosya |
|---|---|
| Ayarlar | `Services/UploadSettings.cs` |
| Saklama job | `Services/AttachmentRetentionService.cs` |
| Sahipsiz tarama | `Services/OrphanAttachmentScanService.cs` |
| Kayıt | `Program.cs` (`AddHostedService`) |
| Test | `AttachmentSmokeTests` (E06 / E07*) |
| UAT | `docs/test/uat-kabul-testi.md` → K-15, K-16 |

Yönetim gözden geçirme ekranı (`/Reports/ManagementReview`) depolama bölümünde Retention / OrphanScan durumunu gösterir.
