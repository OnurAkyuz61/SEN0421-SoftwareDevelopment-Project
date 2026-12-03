# Uploads/ retention policy

In line with ISO 9001 cl. 7.5.3 (disposal of records) and KVKK, soft delete + hard delete after a retention period are applied so that removed attachments do not pile up forever.

## Flow summary

1. **Removal (soft delete):** the user / agent removes an attachment → `Attachment.IsDeleted = true`, `DeletedAt` is written; the file stays in `Uploads/` (a wrong deletion can be undone, and the audit can see "what was removed"). Download and lists are closed.
2. **Permanent deletion (hard delete):** `AttachmentRetentionService` deletes expired records from disk and the table; each deletion → `AuditLogs` → `AttachmentPurged`.
3. **Orphan scan:** `OrphanAttachmentScanService` finds files in `Uploads/` that have no record in the two attachment tables (`Attachments`, `NonconformityAttachment`); by default it only reports.

## Configuration (`appsettings.json` → `Uploads`)

### `Retention` → `AttachmentRetentionService`

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | If `false`, the cleanup job never runs |
| `Days` | `90` | `DeletedAt` + days < now → delete permanently |
| `SweepMinutes` | `1440` | Scan interval (minutes; once a day by default) |
| `BatchSize` | `200` | Maximum attachments deleted per round |

Example (environment variables):

```bash
Uploads__Retention__Enabled=true
Uploads__Retention__Days=90
```

### `OrphanScan` → `OrphanAttachmentScanService`

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Scan on/off |
| `ScanMinutes` | `1440` | Scan interval |
| `MinAgeMinutes` | `60` | Newer files are not touched (uploads in progress) |
| `DeleteFiles` | `false` | **Off:** log report only. Verify the logs before turning it on |
| `MaxReported` | `20` | Maximum number of file names written to the log |

> Soft-deleted attachments are not deleted by OrphanScan; only Retention cleans them up.

## Safety rules (summary)

- Only `IsDeleted` and expired attachments are considered; attachments that were not removed are not touched.
- The disk file is deleted first, then the record; if the file cannot be deleted, the record is kept (next round).
- An unexpected `StoredFileName` is skipped (never leaving Uploads).
- Nonconformity evidence counts as a "file with a record"; it is never deleted as an orphan by mistake.

## Code references

| Component | File |
|---|---|
| Settings | `Services/UploadSettings.cs` |
| Retention job | `Services/AttachmentRetentionService.cs` |
| Orphan scan | `Services/OrphanAttachmentScanService.cs` |
| Registration | `Program.cs` (`AddHostedService`) |
| Test | `AttachmentSmokeTests` (E06 / E07*) |
| UAT | `docs/test/uat-acceptance-test.md` → K-15, K-16 |

The management review screen (`/Reports/ManagementReview`) shows the Retention / OrphanScan status in the storage section.
