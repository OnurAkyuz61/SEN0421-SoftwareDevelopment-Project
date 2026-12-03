# Güvenlik incelemesi — OWASP Top 10 (2021)

**Kapsam:** ServiceDesk `main` (Sprint 3 sonrası), ASP.NET Core 8 MVC  
**İnceleme:** Rana Neslihan Kurt · Aralık 2026 (bug-bash haftası)  
**Yöntem:** Kaynak kod incelemesi + otomatik entegrasyon testleri + gerçek tarayıcıda (Chromium) kavram kanıtı

## Özet

| Sonuç | Sayı |
|---|---|
| Bulunan ve düzeltilen açık | 4 (1 yüksek, 2 orta, 1 düşük) |
| Hafifletilen kütüphane açığı | 1 (CVE-2025-3573, orta) |
| Sorunsuz bulunan kontrol alanı | IDOR, CSRF, açık yönlendirme, SQL enjeksiyonu, kimlik doğrulama, oturum |
| Bilinçli olarak kabul edilen risk | 2 (aşağıda) |

En önemli bulgu: **ek dosyasının adı üzerinden depolanmış XSS (BUG-001)**. Normal bir kullanıcı, adı özel hazırlanmış bir dosya yükleyerek, o dosyayı silmeye çalışan destek personelinin veya yöneticinin tarayıcısında kod çalıştırabiliyordu. Düzeltildi; ayrıca bütün sayfalara nonce tabanlı Content-Security-Policy eklendi. Bundan sonra benzer bir hata yapılsa bile tarayıcı satır içi betiği çalıştırmaz.

---

## Bulgular

### BUG-001 · Dosya adından depolanmış XSS — **Yüksek** · Düzeltildi

| | |
|---|---|
| OWASP | A03 Injection (XSS) |
| Yer | `Views/Shared/_AttachmentList.cshtml`, `Views/Shared/_EvidenceList.cshtml` |
| Kim tetikler | Ek yükleyebilen herhangi bir kullanıcı (son kullanıcı dahil) |
| Kim etkilenir | Dosyayı silmek için "Kaldır"a basan personel / yönetici |

**Sorun.** Silme düğmesi şuydu:

```html
<button onclick="return confirm('&quot;@f.FileName&quot; kaldırılsın mı? …');">
```

Razor dosya adını HTML olarak kodluyor (`'` → `&#x27;`), ancak tarayıcı öznitelik değerini JavaScript'e vermeden **önce bu kodları geri çözüyor**. HTML kodlaması bu bağlamda (HTML özniteliği içindeki JavaScript dizgesi) koruma sağlamaz. `UploadPolicy.SafeFileName` de `'`, `+`, `(`, `)` karakterlerini temizlemiyor.

**Kavram kanıtı.** `a'+(window.HACKED=1)+'.png` adlı geçerli bir PNG yüklendi; eski kodla Chromium'da "Kaldır"a basıldığında `window.HACKED === 1` oldu. Gerçek saldırıda bu kod, personelin oturumuyla (antiforgery belirteci sayfada olduğu için) talep kapatma, kullanıcı rolü değiştirme gibi işlemler yapabilir.

**Düzeltme.**
1. Satır içi olay öznitelikleri (17 adet, 9 view) kaldırıldı. Yerlerine `data-confirm="…"` ve `data-sd-action="print|back"` öznitelikleri kondu. Metin `wwwroot/js/ui-actions.js` içinde `confirm()`'e **düz metin** olarak veriliyor.
2. Bütün sayfalara Content-Security-Policy eklendi (BUG-004). `script-src` yalnızca `'self'` ve istek başına üretilen nonce'a izin veriyor, yani benzer bir hata tekrar yapılsa bile satır içi betik çalışmaz.

**Doğrulama.** Aynı dosya adıyla yeni kod Chromium'da denendi: onay penceresi adı düz metin olarak gösteriyor, `window.HACKED` tanımsız kalıyor. Otomatik test: `GuvenlikTaramasiTests.Dosya_adindaki_tirnak_JavaScripte_kacamaz`. Ayrıca dokuz ekranda satır içi olay özniteliği kalmadığını `Sayfalarda_satir_ici_olay_ozniteligi_ve_noncesiz_betik_yoktur` doğruluyor.

### BUG-004 · Güvenlik başlıkları eksik — **Orta** · Düzeltildi

| | |
|---|---|
| OWASP | A05 Security Misconfiguration |
| Önceki durum | Yalnızca `X-Content-Type-Options: nosniff` vardı (ek dosyaların ayrıca sandbox CSP'si vardı) |

**Eklenenler** (`Services/SecurityHeaders.cs`, ayarlar `appsettings.json → SecurityHeaders`):

| Başlık | Değer | Neye karşı |
|---|---|---|
| `Content-Security-Policy` | `default-src 'self'; script-src 'self' 'nonce-…'; style-src 'self' 'unsafe-inline' fonts.googleapis.com; font-src 'self' data: fonts.gstatic.com; img-src 'self' data: blob:; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'` (+ canlıda `upgrade-insecure-requests`) | XSS, veri sızdırma, clickjacking |
| `X-Content-Type-Options` | `nosniff` | İçerik türü tahmini |
| `X-Frame-Options` | `DENY` | Clickjacking (eski tarayıcılar) |
| `Referrer-Policy` | `strict-origin-when-cross-origin` | Adres çubuğundaki talep numaralarının dış sitelere sızması |
| `Permissions-Policy` | `camera=(), microphone=(), geolocation=(), payment=(), usb=()` | Tarayıcı özelliklerinin kötüye kullanımı |
| `Cross-Origin-Opener-Policy` | `same-origin` | Başka sitenin açtığı pencereden erişim |
| `Server` | *(gönderilmiyor)* | Sunucu yazılımının ifşası |

Satır içi `<script>` blokları (11 adet) `nonce="@Context.CspNonce()"` taşıyor.

**Doğrulama:** `GuvenlikTaramasiTests` (başlıklar, nonce eşleşmesi, ek dosyada sandbox CSP'nin korunması), `CanliOrtamTests.Canli_CSP_guvensiz_istekleri_httpsye_yukseltir`, `QaBirimTests` (CSP metni).

**Yayına alma önerisi:** Gözden kaçmış bir satır içi betik varsa CSP onu engeller. İlk gün `SecurityHeaders:CspReportOnly = true` ile çalıştırıp tarayıcı konsolunu izleyin. `tools/tarayici-testi` aracı CSP ihlallerini de raporluyor.

### BUG-003 · DevLogin canlıda 404 yerine 400 dönüyordu — **Düşük** · Düzeltildi

| | |
|---|---|
| OWASP | A05 / A01 (bilgi ifşası) |
| Yer | `Filters/DevelopmentOnlyAttribute.cs` |

`[DevelopmentOnly]` "antiforgery dahil her şeyden önce çalışıp 404 döner, adresin varlığı bile anlaşılmaz" diye belgelenmişti. Ancak bir *resource filter*'dı. `[ValidateAntiForgeryToken]` ise bir *authorization filter* ve MVC'de yetki filtreleri kaynak filtrelerinden önce çalışır (`Order` bu sırayı değiştirmez). Sonuç: canlı ortamda belirteçsiz `POST /Account/DevLogin` **400** alıyordu, bu da adresin var olduğunu belli ediyordu. Filtre yetki aşamasına (`IAuthorizationFilter`, `Order = int.MinValue`) taşındı.

**Doğrulama:** `CanliOrtamTests.DevLogin_belirtecsiz_istekte_404_doner` ve `DevLogin_belirtecli_istekte_de_404_doner_ve_oturum_acmaz` (Production ortamında).

### BUG-002 · jquery-validation 1.19.5 — CVE-2025-3573 — **Orta** · Hafifletildi

Ayrıntı: [kutuphane-taramasi.md](kutuphane-taramasi.md).

---

## OWASP Top 10 kontrol listesi

| # | Kategori | Durum | Kanıt / not |
|---|---|---|---|
| A01 | Broken Access Control: **IDOR** | ✅ | Portal talep / ek / yorum uçları talep sahipliğini sunucuda kontrol ediyor (`FindMyTicketAsync`, `LoadPortalTicketAsync`, `AttachmentPolicy.CanView`). Yetkisiz erişimde **404** dönüyor, yani kayıt numarası denenerek varlık yoklaması yapılamıyor. Testler: `AuthorizationMatrixTests` (rol × ekran matrisi), `InternalNoteLeakTests`, `GuvenlikTaramasiTests.Kullanici_baskasinin_talebini_goremez`, `…yorum_yazamaz`. |
| A01 | **Açık yönlendirme** (`returnUrl` / `returnTo`) | ✅ | `returnUrl` kullanan bütün uçlar (onay, bildirim, kullanıcı işlemleri, giriş) `Url.IsLocalUrl` ile korunuyor. Giriş sonrası `LocalRedirect` + `/Account` hariç tutma uygulanıyor. `returnTo` yalnızca `"modal"` değerine bakıyor, adres olarak kullanılmıyor. 7 saldırı yükü denendi (`//evil`, `/\evil`, `\\evil`, `https:evil`, `javascript:` …): `GuvenlikTaramasiTests.Giris_returnUrl…`, `Bildirim_okundu_returnUrl…`. |
| A01 | Rol bazlı yetki | ✅ | `[AuthorizeRole]` her controller'da. Kapsam: `AuthorizationCoverageTests` (her action'ın yetki özniteliği), `AuthorizationMatrixTests`. Zorla çıkışı yalnızca yönetici yapabilir: `GirisVeOturumSmokeTests.Destek_personeli_zorla_cikis_yapamaz`. |
| A02 | Cryptographic Failures | ✅ | Şifreler `PasswordHasher<AppUser>` (PBKDF2). OTP `RandomNumberGenerator` ile üretiliyor ve sabit sürede karşılaştırılıyor. Sıfırlama ve davet belirteçlerinin yalnızca SHA-256 özeti saklanıyor. Oturum çerezi canlıda `Secure; HttpOnly; SameSite=Lax` (`CanliOrtamTests.Oturum_cerezi_guvenli_ve_HttpOnly`). Canlıda HSTS açık. |
| A03 | Injection: **XSS** | ⚠️→✅ | BUG-001 düzeltildi. Razor varsayılan olarak kodluyor. Tek `Html.Raw` kullanımı `JsonSerializer.Serialize` çıktısı (güvenli). JS'te `innerHTML` yazan 4 yer incelendi: `article-suggest.js` `escapeHtml` kullanıyor, `upload.js` dosya adını `textContent` ile yazıyor, `portal-modals.js` sunucuda kodlanmış HTML'i yazıyor. Test: `Talep_basligi_ve_yorumdaki_html_kodlanir`. |
| A03 | Injection: SQL | ✅ | Ham SQL (`FromSqlRaw` / `ExecuteSqlRaw`) yok; bütün sorgular EF Core LINQ ile parametreli. |
| A04 | Insecure Design | ✅ | OTP gönderim sınırı (4), kod deneme sınırı (5), şifre deneme kilidi (15 dakikada 5), istek sınırı (`RateLimiting`), eşzamanlı oturum sınırı (1). Hepsi smoke testlerde var. |
| A05 | Security Misconfiguration | ⚠️→✅ | BUG-003, BUG-004. `appsettings.Production.json` + `ProductionReadiness` (LocalDB / eksik bağlantı dizesiyle canlıda uygulama açılmaz). `AllowedHosts` canlıda alan adına kısıtlandı. Hata sayfası teknik ayrıntı göstermiyor. |
| A06 | Vulnerable Components | ⚠️ | [kutuphane-taramasi.md](kutuphane-taramasi.md) |
| A07 | Identification & Auth Failures | ✅ | İki adımlı giriş, kilit, mutlak oturum süresi (8 saat), boşta kalma süresi (30 dk, uyarılı), 90 günlük şifre yenileme, son 5 şifreyi yasaklama, ilk girişte zorunlu değişiklik. Hepsi otomatik test ediliyor: [smoke-testleri.md](smoke-testleri.md). |
| A08 | Software & Data Integrity | ✅ | **CSRF:** form gönderen bütün POST uçları `[ValidateAntiForgeryToken]` taşıyor (`AntiforgeryCoverageTests` hepsini otomatik tarıyor). JSON uçları (toplu atama, chatbot, SLA API) içerik türüyle korunuyor: başka bir siteden gönderilen form türleri 415 alıyor (`JSON_ucu_siteler_arasi_form_turunu_kabul_etmez`). Dosya yüklemede imza kontrolü yapılıyor. |
| A09 | Logging & Monitoring | ⚠️→✅ | Günlük artık dosyaya yazılıyor (`Logs/servicedesk-YYYYMMDD.log`). Hata sayfasındaki takip numarası günlükte istisnayla birlikte bulunuyor (`HataIzlemeKoduTests`). Denetim kaydı (`AuditLog`) zaten vardı. |
| A10 | SSRF | ✅ | Kullanıcı girdisinden adres oluşturulup sunucudan istek atılmıyor. Chatbot'un API adresi yapılandırmadan geliyor. |

## Bilinçli olarak kabul edilen riskler

1. **`style-src 'unsafe-inline'`:** View'larda 116 `style=""` özniteliği var ve Bootstrap satır içi stil yazıyor. Stil enjeksiyonu betik çalıştıramaz, risk düşük. Sonraki adım: stilleri CSS sınıflarına taşıyıp bu izni kaldırmak.
2. **Kritik bildirimlerde e-posta kanalı kapatılabilir:** SLA ihlali, eskalasyon ve onay bekleyen bildirimlerde **uygulama içi kanal kilitli** (kapatılamıyor, form kurcalansa bile). E-posta kanalı ise ekibin mevcut tasarım kararıyla kişisel tercihe bırakılmış (`NewFeatureTests.Kanal_secimi…` bunu açıkça test ediyor). E-postanın da kilitlenmesi istenirse `NotificationChannelPolicy`'ye `EmailLocked` eklenmesi yeterli.

## Testleri çalıştırma

```bat
cd ServiceDesk
qa-kontrol.bat
```

Güvenlik testleri tek başına: `dotnet test ServiceDesk.Tests --filter "FullyQualifiedName~GuvenlikTaramasi|FullyQualifiedName~CanliOrtam|FullyQualifiedName~QaBirim"`
