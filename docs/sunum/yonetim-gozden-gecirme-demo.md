# Yönetim gözden geçirme — demo senaryosu (SDS-265)

ISO 9001 md. 9.3 "yönetimin gözden geçirmesi" paketinin sunumda nasıl gösterileceği, hangi sayının nereden geldiği ve ekran ile CSV çıktısının nasıl eşleştiği.

**Ekran:** `/Reports/ManagementReview` · **CSV:** `/Reports/ManagementReviewCsv`
**Yetki:** yalnızca Destek / Yönetici. Son kullanıcı her iki adrese de erişemez (test: `ReportCsvTests.Rapor_csv_uclari_son_kullaniciya_kapali`).

---

## Demo öncesi hazırlık

```bash
cd ServiceDesk/ServiceDesk
demo-sifirla.bat            # Windows   (macOS/Linux: ./demo-sifirla.sh)
dotnet run
```

Paket salt okunur: hiçbir kayıt üretmez, şema değiştirmez. Aynı dönemi istediğin kadar açabilirsin.

> Rapor dolu görünsün istiyorsan sıfırlamayı daha çok taleple yap: `demo-sifirla.bat 300`. Örnek veri SLA ihlali, düşük puanlı anket, uygunsuzluk ve eskalasyon da üretir.

## Adım adım senaryo

| # | Adım | Ne söylenir |
|---|---|---|
| 1 | `admin@servicedesk.local` / `admin123` ile gir, OTP kanalı **SMS** seç, kodu giriş ekranındaki demo kutusundan al | Yönetici rolü gerekiyor; paket yönetimin gözden geçirme girdisi |
| 2 | Sol menü → **Raporlar → Yönetim gözden geçirme** | Dağınık ekranlardaki md. 9.3 girdileri tek dönemsel sayfada |
| 3 | Dönemi boş bırak, **Uygula** | Varsayılan dönem: içinde bulunulan ay ile birlikte **son 3 ay** (çeyrek). Gözden geçirme günlük bir ekran değil |
| 4 | Üstteki **1 · Göstergeler** bölümünü göster | Her göstergenin yanında **önceki eşit uzunlukta dönem** ve değişim oku var. Yön göstergeye göre: SLA uyumunun artması iyi, ortalama çözüm süresinin artması kötü |
| 5 | **2 · Uygunsuzluk ve düzeltici faaliyetler** | Kaynak bazlı kırılım (SLA ihlali / düşük memnuniyet / manuel) + termin uyumu + **etkinlik doğrulama oranı** (md. 10.2.1 d) |
| 6 | **3 · Anket sonuçları ve CSAT eğilimi** | Ortalamanın yanında ölçümün kendi kalitesi: kaç yanıt geldi, yanıt oranı, eşik altı yanıt. İki yanıttan gelen 4,8 dönemi temsil etmez |
| 7 | **4 · Bilgi bankası ve cevaplanamayan sorular** | Sürekli iyileştirme girdisi (md. 10.3): hiç kullanılmayan / eskimiş / olumsuz oy almış makaleler ve chatbot'un cevaplayamadığı sorular |
| 8 | **5 · Depolama ve saklama** | Kaynakların yeterliliği (md. 9.3.2 d): dosya hacmi, saklama süresi dolanlar, taramadan geçmeyenler |
| 9 | **6 · Eskalasyon** ve **Değişiklik onayları** | Süreç performansı: eskalasyon seviyeleri, onay oranı, ortalama karar süresi |
| 10 | **CSV indir** düğmesine bas | Ekrandaki dönem CSV'ye aynen taşınır (bağlantı `From`/`To` parametrelerini taşıyor). Dosya Türkçe Excel'de çift tıkla açılır |
| 11 | **Yazdır** düğmesine bas | Menü, üst bar ve süzgeç formu kâğıda çıkmaz; bölümler sayfa ortasından bölünmez |

## Dönem mantığı

| Kavram | Kural |
|---|---|
| Dönem | `From` – `To`, **bitiş günü dönemin içinde** (30 Kasım seçilirse o gün de sayılır) |
| Varsayılan | İçinde bulunulan ayın 1'i eksi 2 ay → bugün |
| Önceki dönem | Aynı uzunlukta, bitişi bu dönemin başlangıcının bir gün öncesi |
| Ters aralık | `From > To` verilirse sessizce boş rapor üretmez, aralığı çevirir |

---

## Ekran ↔ CSV eşleşmesi

CSV uzun biçimde: `Bölüm;Gösterge;Değer;Önceki Dönem;Değişim`. Ekran ve CSV **aynı kaynaktan** beslenir — ikisi de `ManagementReviewService.BuildAsync(dönem)` çağırır, CSV satırları `ManagementReviewPolicy.CsvRows` ile aynı rapor nesnesinden üretilir. Bu yüzden ikisi birbirinden ayrı düşemez.

| Ekran bölümü | Ekrandaki gösterge | CSV `Bölüm` | CSV `Gösterge` | Değer nereden geliyor |
|---|---|---|---|---|
| (başlık) | Seçili dönem | `Dönem` | Gözden geçirme dönemi / Gün sayısı / KPI snapshot günü / Rapor zamanı | `ManagementReviewPeriod` |
| 1 · Göstergeler | Toplam talep, Çözülen | `KPI` | Toplam talep, Çözülen talep | `KpiSnapshot` (günlük snapshot'ların dönem toplamı) |
| 1 · Göstergeler | SLA uyumu %, SLA ihlali | `KPI` | SLA uyumu (%), SLA ihlali | `KpiService`: `100 × (toplam − ihlal) / toplam` |
| 1 · Göstergeler | İlk yanıt SLA uyumu % | `KPI` | İlk yanıt SLA uyumu (%) | Yalnızca ilk yanıt hedefi olan talepler sayılır |
| 1 · Göstergeler | Ortalama çözüm / ilk yanıt (saat) | `KPI` | Ortalama çözüm (saat), Ortalama ilk yanıt (saat) | `ResolvedAt − CreatedAt` ortalaması |
| 1 · Göstergeler | Yeniden açılma | `KPI` | Yeniden açılma | `Ticket.ReopenCount` toplamı |
| 1 · Göstergeler | CSAT, anket yanıtı, yanıt oranı, düşük puanlı | `KPI` | Memnuniyet (CSAT), Anket yanıtı, Anket yanıt oranı (%), Düşük puanlı yanıt | `SurveyAnswer.Score` ortalaması; düşük puanlı = yanıt ortalaması `Quality:LowSatisfactionThreshold` altında |
| 2 · Uygunsuzluk | Kaynak satırları + TOPLAM | `Uygunsuzluk` | `<kaynak> · toplam / açık / işlemde / kapalı` | `Nonconformity` kayıtları, `DetectedAt` döneme göre |
| 2 · Uygunsuzluk | Ortalama kapanış, termin uyumu | `Uygunsuzluk` | `<kaynak> · ortalama kapanış (gün)`, `· termin uyumu (%)`, `· termini geçen açık` | `ClosedAt − DetectedAt`; termin uyumu = `ClosedAt ≤ DueAt` oranı |
| 2 · Uygunsuzluk | Etkinlik doğrulama % | `Uygunsuzluk` | `<kaynak> · etkinlik doğrulama (%)` | Kapalı kayıtlardan `EffectivenessVerified = true` oranı (md. 10.2.1 d) |
| 3 · Anket | Yanıt sayısı, ortalama, eşik altı, yanıt oranı, yorum | `Anket` | Yanıt sayısı, Ortalama puan, Eşik altı yanıt, Yanıt oranı (%), Yorum yazan | `SurveyResponse` + `SurveyAnswer` |
| 3 · Anket | Soru bazlı ortalama (zayıf boyut) | `Anket` | `Soru · <soru metni>` | Soru bazında ortalama; `Değişim` kolonunda cevap sayısı |
| 3 · Anket | CSAT eğilimi (aylık) | `Anket eğilimi` | `<ay>` | Yanıt ortalamalarının ay bazında ortalaması |
| 4 · Bilgi bankası | Yayında / taslak / onay bekleyen | `Bilgi bankası` | Yayında makale, Taslak / onay bekleyen / reddedilen | `KnowledgeArticle.Status` |
| 4 · Bilgi bankası | Makaleyle çözülen talep | `Bilgi bankası` | Makaleyle çözülen talep | `Ticket.ResolvedByArticleId` |
| 4 · Bilgi bankası | Hiç kullanılmamış / eskimiş / olumsuz | `Bilgi bankası` | Hiç kullanılmamış, Kullanımı eskimiş, Olumsuz geri bildirimli | `KnowledgeUsagePolicy` eşikleri |
| 4 · Bilgi bankası | En çok kullanılan / gözden geçir listeleri | `Bilgi bankası · en çok kullanılan`, `· gözden geçir` | makale başlığı | `UsedCount`, `LastUsedAt`, oylar |
| 4 · Bilgi bankası | Cevaplanamayan sorular | `Chatbot`, `Chatbot · en çok sorulan` | Cevaplanamayan soru / sorulma sayısı | `ChatbotQuestion` (`IsResolved = false`) |
| 5 · Depolama | Talep eki / kanıt / toplam (dosya, bayt) | `Depolama` | Talep eki, Uygunsuzluk kanıtı, Toplam, Dönemde yüklenen | `Attachment` + `NonconformityAttachment` |
| 5 · Depolama | Temizlik bekleyen, süresi dolmuş | `Depolama` | Kaldırılmış temizlik bekleyen, Saklama süresi dolmuş | Soft-delete + `Uploads:Retention:Days` |
| 5 · Depolama | Şüpheli / taranamamış | `Depolama` | Şüpheli / taranamamış / taranmamış | `Attachment.ScanStatus` |
| 5 · Depolama | Saklama politikası özeti | `Saklama politikası` | Temizlik açık, Saklama süresi (gün), Sahipsiz dosya taraması | `appsettings.json → Uploads` |
| 6 · Eskalasyon | Toplam, manuel/otomatik, etkilenen talep, yedek, ortalama gecikme | `Eskalasyon` | aynı adlar | `EscalationRecord`, `OccurredAt` döneme göre |
| 6 · Eskalasyon | Seviye kırılımı | `Eskalasyon` | `Seviye <n>` | `EscalationRecord.Level` |
| 6 · Değişiklik onayları | Değişiklik talebi, bekleyen, onaylanan/reddedilen, onay oranı | `Onay` | aynı adlar | Dönemde **açılan** değişiklik talepleri |
| 6 · Değişiklik onayları | Verilen karar, vekaleten, yeniden gönderilen, ortalama karar süresi | `Onay` | aynı adlar | `ChangeApproval.DecidedAt` döneme göre |

**Eksik bölüm yok:** ekranın 6 bölümü CSV'nin 14 bölüm etiketiyle tamamen karşılanıyor. Test: `ReportCsvTests.ManagementReviewCsv_bom_ayirici_turkce_karakter_ve_ondalik` zorunlu bölümlerin hepsini arıyor.

### Sunumda söylenecek tek cümle

> Ekran ve CSV aynı hesaptan beslenir: ikisi de `ManagementReviewService.BuildAsync(dönem)` çağırır, CSV yalnızca aynı rapor nesnesini uzun biçime çevirir. Bir göstergeyi tek yerde düzeltmek ikisini birlikte düzeltir.

---

## CSV biçimi (doğrulanmış)

`ReportCsvTests` her maddeyi gerçek HTTP indirmesiyle, bayt düzeyinde kontrol ediyor:

| Özellik | Değer | Neden |
|---|---|---|
| Kodlama | UTF-8 + **BOM** (`EF BB BF`) | BOM olmadan Excel dosyayı sistem kod sayfasıyla açar, Türkçe karakterler bozulur |
| Alan ayırıcı | **`;`** | Türkçe yerel ayarda Excel'in liste ayırıcısı; dosya çift tıkla kolonlara bölünür |
| Ondalık ayırıcı | **`,`** (virgül) | `;` ile ondalık virgül birlikte gelir. Nokta ile yazılsa Excel noktayı binlik ayırıcı sanıp hücreyi **metin** bırakır; toplama ve grafik çalışmaz |
| Tırnaklama | Hücre `;` `"` CR veya LF içeriyorsa tırnaklanır, içteki tırnak ikizlenir | Makale başlığı / chatbot sorusu kullanıcı verisi; satır kaydırmamalı |
| Formül koruması | `=` `+` `-` `@` ile başlayan **sayı olmayan** hücrenin başına `'` | CSV formula injection. Negatif sayılar (`-5,2`) sayı sayılır, kesme işareti almaz |
| Satır sonu | `\r\n` | Excel uyumu |

### Türkçe Excel'de açılış kontrolü (demo sırasında gösterilebilir)

1. CSV indir → dosyaya **çift tıkla** (içe aktarma sihirbazı gerekmez).
2. Kolonların `Bölüm / Gösterge / Değer / Önceki Dönem / Değişim` olarak ayrıldığını göster.
3. `Değer` kolonundaki bir orana tıkla: formül çubuğunda sayı görünür, hücre **sağa yatık** (sayı) hizalanır — metin değil.
4. Türkçe karakterli bir makale başlığının (ör. "Yazıcı kağıt sıkışması giderme") doğru göründüğünü göster.

---

## Bilinen kısıt

**Ekranın sayı biçimi işletim sisteminin diline bağlı.** `Program.cs` içinde kültür sabitlenmemiş, bu yüzden Razor görünümleri sunucunun kültürünü kullanıyor: Türkçe bir makinede ekran da virgüllü gösterir (CSV ile aynı), İngilizce bir makinede ekran noktalı gösterirken CSV virgüllü kalır. CSV tarafı artık **her makinede** Türkçe Excel biçiminde; ekranın da deterministik olması için uygulama kültürünün `tr-TR` olarak sabitlenmesi gerekiyor — bu **SDS-350**'nin (tarih/saat ve biçim taraması) kapsamında.
