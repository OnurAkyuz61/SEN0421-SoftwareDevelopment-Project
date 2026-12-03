# Performans raporu (SDS-354 / SDS-355)

Liste ekranlarının 1000 taleplik demo veriyle ölçümü, yapılan düzeltmeler ve veritabanı indekslerinin gözden geçirilmesi.

## Ölçüm yöntemi

**Ortam:** SQL Server LocalDB (`MSSQLLocalDB`), ASP.NET Core 8, net8.0, Windows 11.
**Veri:** 1000 talep — `DevDataSeeder` ölçeklenebilir modu (SDS-357) ile üretildi: 1000 talep, 1000 yorum, 366 anket yanıtı (1098 cevap satırı), 209 uygunsuzluk, 156 eskalasyon, 222 değişiklik detayı; açılış tarihleri 125 güne yayılı.
**Veritabanı:** ölçüm `ServiceDeskPerfTest` adlı **ayrı** bir veritabanında yapıldı; geliştirme veritabanı `ServiceDeskDb` ölçüm için kullanılmadı ve ölçüm veritabanı sonunda düşürüldü.

Ölçüm altyapısı test projesinde duruyor ve tekrar koşulabilir:

```bash
cd ServiceDesk
SERVICEDESK_PERF=1 SERVICEDESK_PERF_TICKETS=1000 dotnet test ServiceDesk.Tests/ServiceDesk.Tests.csproj --filter ListPerformanceTests
```

| Dosya | İş |
|---|---|
| `ServiceDesk.Tests/Integration/PerfHarness.cs` | `SqlCommandCounter` (EF `DbCommandInterceptor` ile çalışan SQL komutlarını sayar), `PerfFactory` (uygulamayı gerçek `Program.cs` ile ama ölçüm veritabanına bağlayarak ayağa kaldırır), `PerfFactAttribute` (ortam değişkeni yoksa testi atlar) |
| `ServiceDesk.Tests/Integration/ListPerformanceTests.cs` | Bütün liste / rapor ekranlarını açar, sorgu sayısı + süre tablosu üretir; `/Dashboard` sorgularını ayrıca döker |

Her sayfa önce bir kez ısıtılır, sonra 5 kez istenir; tabloda **ortanca** süre ve ölçülen **en yüksek** sorgu sayısı var. Sayfalar gerçek giriş akışından (şifre → OTP → kod) geçen bir oturumla açılır, yani ölçüm middleware, filtre, controller ve Razor görünümünün tamamını kapsar.

### Ölçümün güvenilirliği hakkında dürüst not

İlk ölçüm turu soğuk LocalDB ve soğuk dosya önbelleğiyle alındığı için **dokunulmayan ekranlar da** hızlı görünmüştü (ör. `/Audit` 19,5 ms → 7,2 ms). Bu yanıltıcı olduğu için düzeltmeler `git stash` ile geçici olarak geri alınıp **aynı sıcaklıkta** yeni bir "önce" ölçümü yapıldı; aşağıdaki tablo bu adil karşılaştırmadır.

- **Sorgu adedi tekrarlanabilir:** iki ayrı "sonra" koşusunda ekran başına sayılar birebir aynı çıktı (toplam 201).
- **Süre oynuyor:** aynı kod için iki koşu arasında ±%50'ye kadar fark var (Dashboard 23,7 / 42,3 ms). Bu yüzden tabloda iki "sonra" koşusu da verildi ve **5 ms altındaki süre farkları anlamlı sayılmadı.**

## Ölçüm sonuçları (1000 talep)

| Ekran | Önce (sorgu) | Sonra (sorgu) | Önce (ms) | Sonra (ms, 2 koşu) | Yapılan değişiklik |
|---|---|---|---|---|---|
| Dashboard | 27 | **19** | 35,2 | 23,7 / 42,3 | 8 ayrı `COUNT` → tek koşullu toplam; CSAT SQL `AVG` |
| Talepler (liste) | 8 | 8 | 8,8 | 8,8 / 9,1 | — (indeks: `IsDeleted, CreatedAt`) |
| Talepler (filtreli) | 8 | 8 | 13,0 | 10,0 / 10,6 | — (indeks: `Status, CreatedAt`) |
| Talepler (arama) | 8 | 8 | 21,0 | 32,2 / 22,7 | — (`LIKE '%...%'`, indeksle hızlanmaz) |
| Talepler (arşiv) | 7 | 7 | 8,1 | 7,3 / 8,3 | — |
| Kullanıcılar | 10 | 10 | 8,7 | 9,3 / 9,5 | — |
| Giriş denemeleri | 10 | 10 | 10,6 | 7,7 / 10,7 | — |
| Denetim kaydı | 7 | 7 | 7,9 | 7,2 / 7,5 | — |
| Denetim (kritik) | 7 | 7 | 6,4 | 8,7 / 7,0 | — |
| Bildirimler | 7 | 7 | 7,9 | 7,2 / 7,5 | — |
| Bilgi bankası | 9 | 9 | 11,6 | 11,3 / 13,8 | — |
| Bilgi bankası (arama) | 9 | 9 | 9,3 | 8,3 / 9,3 | — |
| **Uygunsuzluklar** | 8 | 9 | **63,9** | **14,9 / 21,4** | Sayfalama eklendi (5 `Include` ile tüm kayıtlar çekiliyordu) |
| Anket sonuçları | 10 | 11 | 19,6 | 20,3 / 22,5 | Tüm cevap satırı taraması → iki `GROUP BY` |
| Rapor: eskalasyon | 18 | **14** | 16,2 | 15,8 / 27,5 | 5 ayrı aggregate → tek koşullu toplam |
| Rapor: uygunsuzluk | 8 | 8 | 17,1 | 10,8 / 12,0 | — |
| **Rapor: yönetim gözden geçirme** | **48** | **27** | 35,6 | 26,7 / 27,4 | Depolama ve operasyon bölümlerindeki 27 ayrı `COUNT`/`SUM` → 5 sorgu |
| Rapor: personel efor | 9 | 9 | 7,5 | 7,7 / 10,4 | — |
| Rapor: makale kullanımı | 9 | 9 | 7,2 | 8,3 / 7,4 | — |
| **Portal (taleplerim)** | 3 | 5 | **40,9** | **9,3 / 9,2** | Sayfalama eklendi; sayaçlar tek SQL sorgusunda |
| **Toplam** | **230** | **201** | | | |

Her kimliği doğrulanmış sayfada 2 yerleşik sorgu var (oturumdaki kullanıcı + aktif oturum kontrolü); bu yüzden hiçbir ekran 7 sorgunun altına inmiyor.

### Gürültüyü aşan gerçek kazançlar

1. **`/Nonconformities` 63,9 ms → 14,9–21,4 ms (≈ %70 daha hızlı).** En yavaş ekrandı.
2. **`/Portal` 40,9 ms → 9,2–9,3 ms (≈ %77 daha hızlı).** Demo kullanıcısının 1000 talebi tek seferde çekiliyordu.
3. **`/Reports/ManagementReview` 48 → 27 sorgu (%44 azalma).** En çok sorgu çalıştıran ekrandı.
4. **`/Dashboard` 27 → 19 sorgu (%30 azalma).**

Diğer ekranlardaki süre farkları ölçüm gürültüsü sınırında; onlar için **sorgu adedinin değişmemesi** zaten beklenen sonuç.

### Sorgu sayısının ARTTIĞI üç ekran

Bu bir gerileme değil, bilinçli takas:

| Ekran | Sorgu | Neden |
|---|---|---|
| Uygunsuzluklar | 8 → 9 | Sayfalama bir `COUNT` sorgusu ekler; karşılığında yüzlerce satır + ilişkileri yerine 20 satır çekilir |
| Portal | 3 → 5 | Sayfalama `COUNT`'u + sayaçlar için bir koşullu toplam; karşılığında 1000 satır yerine 20 satır |
| Anket sonuçları | 10 → 11 | Tek tabloyu belleğe çekip LINQ ile hesaplamak yerine iki `GROUP BY`; veri transferi satır sayısıyla artmaz |

## Yapılan düzeltmeler

### 1. Sayfalanmayan iki liste (`PortalController`, `NonconformitiesController`)

`/Portal` kullanıcının **bütün** taleplerini, `/Nonconformities` **bütün** uygunsuzlukları (üstüne beş `Include`: talep, sorumlu, doğrulayan, makale, kanıt dosyaları + yükleyen) tek seferde çekiyordu. İkisine de `Paging.ToPageAsync` eklendi (sayfa başına 20, projedeki diğer listelerle aynı).

**Görünen davranış değişikliği — tek yer:** bu iki tabloda artık sayfalama çubuğu var; tüm kayıtlar aynı ekranda listelenmiyor. Ekranın üstündeki **sayılar değişmedi**: `/Portal`'daki Toplam / Açık / Çözülen sayaçları ve `/Nonconformities`'teki açık kayıt sayacı yine tüm kayıtlar üzerinden, ama bellekte değil tek SQL sorgusuyla hesaplanıyor.

### 2. Tekrarlayan `COUNT` sorguları → tek koşullu toplam

Aynı tabloyu arka arkaya tarayan skaler sorgular tek `SELECT`e indirildi. EF bunları `SUM(CASE WHEN ... THEN 1 ELSE 0 END)` olarak çeviriyor; `/Dashboard` sorgu dökümünden doğrulandı:

```sql
SELECT TOP(1) COUNT(*) AS [Toplam],
       COALESCE(SUM(CASE WHEN [t0].[IsSlaBreached] = CAST(1 AS bit) THEN 1 ELSE 0 END), 0) AS [IhlalToplam],
       ...
```

| Dosya | Önce | Sonra |
|---|---|---|
| `DashboardController` | 8 `COUNT` (toplam, ihlal, ilk yanıt ölçülen/ihlal, açık, açık+atanmamış, onay bekleyen, açık+ihlal) + 2 uygunsuzluk `COUNT` | 2 sorgu |
| `ReportsController.Escalations` | 5 aggregate (manuel, otomatik, yedek, öncelik yükseltilen, ortalama gecikme) | 1 sorgu |
| `ManagementReviewService.StorageAsync` | 13 `COUNT`/`SUM` (iki tablo) | 2 sorgu |
| `ManagementReviewService.OperationsAsync` | 14 aggregate (eskalasyon, değişiklik, onay kararı) | 3 sorgu |

### 3. Tam tablo taraması yerine SQL aggregate

| Yer | Önce | Sonra |
|---|---|---|
| `DashboardController` CSAT | Bütün `SurveyAnswers.Score` satırları belleğe çekilip `Average()` | `AVG(CAST([Score] AS float))` — tek skaler |
| `SurveysController.Index` | Bütün cevap satırları (`QuestionId`, `Score`) belleğe çekilip ortalama, puan dağılımı ve soru bazlı ortalama LINQ ile | `GROUP BY Score` + `GROUP BY QuestionId`; genel ortalama dağılımdan türetilir |

Her ikisinde de okunan veri talep sayısıyla doğrusal artıyordu; artık sabit.

### Sayıların değişmediğinin doğrulanması

`ListPerformanceTests.Dashboard_sayilari_eski_hesapla_ayni` testi, 1000 taleplik veri üzerinde panelin sayaçlarını **eski yolla** (her biri ayrı `COUNT`) veritabanından okuyup ekranda yazılanla karşılaştırıyor: açık talep, atama bekleyen, onay bekleyen, SLA ihlali, toplam talep ve CSAT. Test geçiyor — koşullu toplamlar doğru çevriliyor ve soft-delete süzgeci kaybolmuyor.

Birim + entegrasyon testlerinin tamamı da geçiyor: **585 başarılı, 0 başarısız** (3 performans testi ortam değişkeni verilmediği için atlanır).

### N+1 hakkında bulgu

Projede **lazy loading kapalı** (`UseLazyLoadingProxies` yok, navigasyon özellikleri `virtual` değil). Bu yüzden klasik "görünüm döngüsünde ilişkiye dokununca sorgu atılması" biçiminde N+1 bu uygulamada **oluşamaz**: eksik `Include` sessiz sorgu değil, `null` üretir. Döngü içinde sorgu açan yerler ayrıca tarandı; liste ekranlarında böyle bir yer çıkmadı. Bulunan iki yer yazma / arka plan yolunda ve bu görevin kapsamı dışında — "sonraki adımlar"a yazıldı.

---

## İndeksler (SDS-355)

### Mevcut indeksler doğrulandı (tekrar eklenmedi)

| Tablo / kolon | Durum | Hangi sorgu için |
|---|---|---|
| `Tickets(Number)` benzersiz, `Number IS NOT NULL` filtreli | Zaten vardı | Talep numarası ile arama |
| `Tickets(AssigneeId)` | Zaten vardı | Personelin kendi talepleri, iş yükü |
| `Tickets(CategoryId)`, `Tickets(ServiceItemId)` | Zaten vardı (FK) | Kategori / hizmet kalemi süzgeci |
| `Tickets(ApprovalStatus)` | Zaten vardı | Onay bekleyen talepler |
| `Tickets(Status, SlaDueAt)` | Zaten vardı | `SlaMonitorService`: süresi geçen açık talepler |
| `Notifications(RecipientId, ReadAt, CreatedAt)` | **Zaten vardı** | Bildirim listesi + okunmamış sayacı. Görev metnindeki "bildirim okunma durumu" ihtiyacını tam karşılıyor, yeni indeks gerekmedi |
| `Nonconformities(Status, DueAt)` | Zaten vardı | `/Nonconformities` sıralaması, termin hatırlatma |
| `TicketComments(TicketId, CreatedAt)`, `TicketHistory(TicketId, ChangedAt)` | Zaten vardı | Talep detayı zaman çizelgesi |
| `AuditLogs(Action, CreatedAt)`, `AuditLogs(UserId, CreatedAt)` | Zaten vardı | Denetim kaydı süzgeçleri |

### Eklenen ve kaldırılan indeksler

Migration: `20261129182442_IndeksGozdenGecirme` (dotnet-ef **8.0.10** ile üretildi; `AppDbContextModelSnapshot.cs` diff'i yalnızca bu üç indeks değişikliğini içeriyor, başka fark yok).

Her `Ticket` sorgusunun üstünde global soft-delete süzgeci (`!IsDeleted`) olduğu için sıralama indekslerinin ilk kolonu `IsDeleted` seçildi.

| İndeks | İşlem | Hangi sorgu için | Ölçülen etki |
|---|---|---|---|
| `Tickets(IsDeleted, CreatedAt)` | **Eklendi** | `/Tickets`: `WHERE IsDeleted = 0 ORDER BY CreatedAt DESC` + sayfalama `COUNT`'u | Süre farkı gürültü sınırında (8,8 → 8,8 / 9,1 ms). 1000 satır SQL Server için küçük; indeksin değeri tablo büyüdükçe çıkar |
| `Tickets(Status, CreatedAt)` | **Eklendi** | `/Tickets?status=...`: duruma göre süzüp tarihe göre sıralama | 13,0 → 10,0 / 10,6 ms |
| `Tickets(RequesterId, CreatedAt)` | **Eklendi** | `/Portal`: `WHERE RequesterId = @id ORDER BY CreatedAt DESC` | Sayfalama ile birlikte 40,9 → 9,2 ms |
| `Tickets(Status)` | **Kaldırıldı** | — | Zaten gereksizdi: `Tickets(Status, SlaDueAt)` indeksi `Status` ile başlıyor, aynı aramalara hizmet ediyordu. Üstüne yeni `(Status, CreatedAt)` da eklendi |
| `Tickets(CreatedAt)` | **Kaldırıldı** | — | Yeni `(IsDeleted, CreatedAt)` indeksinin kapsamına girdi; tek başına `CreatedAt` süzgeci kullanan bir sorgu yok (her Ticket sorgusu `IsDeleted` koşulunu taşıyor) |
| `Tickets(RequesterId)` | **Kaldırıldı** | — | EF'in FK için otomatik ürettiği indeks. Yeni `(RequesterId, CreatedAt)` indeksi `RequesterId` ile başladığı için FK aramaları aynı şekilde karşılanıyor |

**Net sonuç: indeks sayısı değişmedi (3 kaldırıldı, 3 eklendi).** Yazma maliyeti artmadı, okuma sorguları ise artık filtre + sıralama ikilisini tek indeksten karşılıyor. Tek kolonluk indeks eklenmedi.

---

## Sonraki adımlar (düzeltilmedi, riskli görülüyor)

1. **MTTR hesabı tüm çözülmüş talepleri okuyor.** `/Dashboard`'da hâlâ şu sorgu var:
   ```sql
   SELECT [t].[CreatedAt], [t].[ResolvedAt] FROM [Tickets] AS [t]
   WHERE [t].[IsDeleted] = 0 AND [t].[ResolvedAt] IS NOT NULL
   ```
   Çözülmüş talep sayısıyla doğrusal büyür (1000 talepte ~600 satır, 100.000 talepte ~60.000). SQL tarafında hesaplamak `DATEDIFF`'e yani SQL Server'a özgü bir fonksiyona bağımlılık yaratıyor; entegrasyon testlerindeki SQLite veritabanında sayfa açılmaz (koddaki yorum bu kararı anlatıyor). **Öneri:** MTTR'yi `KpiSnapshots`'tan okumak ya da sağlayıcıya göre ayrılan bir hesap yolu. Şimdilik dokunulmadı çünkü testlerin veritabanı sağlayıcısını da ilgilendiriyor.

2. **`Tickets(IsDeleted, DeletedAt)` indeksi eklenmedi.** `/Tickets/Archived` ekranı `WHERE IsDeleted = 1 ORDER BY DeletedAt DESC` çalıştırıyor ve bunu karşılayan indeks yok. Demo veride arşivlenmiş talep olmadığı için ölçülebilir bir fayda gösterilemedi; arşiv de taleplerin küçük bir alt kümesi. Arşiv büyürse eklenmeli.

3. **`AuditLogs(CreatedAt)` indeksi eklenmedi.** Süzgeçsiz `/Audit` ekranı `ORDER BY CreatedAt DESC` yapıyor; mevcut indeksler `Action` ve `UserId` ile başlıyor. `AuditLogs` her işlemde büyüyen en hızlı tablo olduğu için orta vadede gerekecek. Şu anki hacimde ekran 7,2–7,5 ms.

4. **Talep araması `LIKE '%...%'` ile çalışıyor.** `/Tickets?q=...` ölçümde 21–32 ms; hiçbir indeks bu deseni hızlandırmaz (SQL Server full-text yok). Aynı kısıt bilgi bankası aramasında da var (`docs/raporlar/chatbot-cevap-kalitesi.md`). Full-text arama ayrı bir iş.

5. **Döngü içinde sorgu açan iki yer** (liste ekranı değil, yazma / arka plan yolu):
   - `DepartmentTransferReassignment`: taşınan her açık talep için `TeamRoundRobin.AssignAsync` çağrılıyor. Çok talepli bir personelin birimi değişirse talep sayısı kadar sorgu çalışır.
   - `Notifications/DailyDigestService`: her kullanıcı için ayrı sayaç sorguları.
   İkisi de nadir çalışan yollar; kullanıcı bir liste ekranı beklemiyor. Yine de talep hacmi büyürse toplu (set bazlı) yazmaya çevrilmeli.

6. **Ölçüm süreleri LocalDB'de oynak.** Daha güvenilir süre karşılaştırması için ölçümün gerçek SQL Server örneğinde ve daha çok tekrarla koşulması gerekir. Sorgu adedi metriği bu gürültüden etkilenmiyor; gerileme takibi için onu kullanmak daha sağlıklı.
