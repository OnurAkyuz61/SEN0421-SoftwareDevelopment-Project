# Kütüphane ve paket güvenlik taraması

**Tarih:** 3 Aralık 2026 · **Kaynak:** OSV / GitHub Advisory / Snyk / GitLab Advisory veritabanları

## İstemci kütüphaneleri (`wwwroot/lib`)

| Kütüphane | Projedeki sürüm | Güncel | Bilinen açık | Karar |
|---|---|---|---|---|
| **jquery-validation** | **1.19.5** | 1.21.x | **CVE-2025-3573** (GHSA-rrj2-ph5q-jxw2): `showLabel()` hata metnini `.html()` ile yazıyor, metin kullanıcı kontrolündeki bir değer içerirse XSS · CVSS 6.1 **Orta** · 1.20.0'da düzeltildi | **Hafifletildi**, dosya güncellemesi önerilir ↓ |
| jquery-validation-unobtrusive | 4.0.0 | 4.0.0 | Yok | Güncel |
| jQuery | 3.6.0 | 3.7.1 | Yok. CVE-2019-11358 3.4.0'da, CVE-2020-11022/11023 3.5.0'da düzeltilmişti | Düşük öncelikli güncelleme (3.7.1, uyumlu) |
| Bootstrap | 5.1.0 | 5.3.x | Yok. CVE-2024-6531 / CVE-2024-6484 yalnızca 3.x–4.x carousel'i etkiliyor ve geri çekildi | Düşük öncelikli güncelleme |
| Bootstrap Icons | 1.11.3 | — | Yok | Güncel |
| Chart.js | 4.4.1 | 4.4.x | Yok | Güncel |

### CVE-2025-3573 için yapılan

1. **Hafifletme (koda eklendi):** `wwwroot/js/validation-tr.js` sonuna `showLabel` sarmalayıcısı eklendi. Hata metni ekrana yazılmadan önce HTML'den arındırılıyor. Kütüphane 1.20+ ise sarmalayıcı yerine kütüphanenin kendi `escapeHtml` ayarını açıyor, yani dosya güncellendiğinde çift kaçış yapmıyor.
   - **Kanıt (Chromium):** `data-val-required="<img src=x onerror=…>"` içeren bir alan eski kodla `window.XSS = 1` çalıştırdı. Yeni kodla metin `&lt;img …&gt;` olarak düz yazıldı ve kod çalışmadı.
2. **Pratik risk:** Bu projede doğrulama metinleri sunucudaki model özniteliklerinden geliyor, kullanıcı girdisinden gelmiyor. Bu yüzden istismar yolu dar. Yine de CSP + hafifletme ile ikinci bir koruma katmanı var.
3. **Kalıcı çözüm (önerilir, 10 dk):** `wwwroot/lib/jquery-validation/dist/` altındaki `jquery.validate.js` ve `jquery.validate.min.js` dosyalarını 1.21.0 sürümüyle değiştirin:
   ```
   https://cdn.jsdelivr.net/npm/jquery-validation@1.21.0/dist/jquery.validate.min.js
   https://cdn.jsdelivr.net/npm/jquery-validation@1.21.0/dist/jquery.validate.js
   ```
   Sonra `dotnet test` ve tarayıcıda bir form doğrulaması deneyin (ör. boş talep formu).

## NuGet paketleri

| Paket | Sürüm | Not |
|---|---|---|
| Microsoft.EntityFrameworkCore.SqlServer | 10.0.14 | .NET 10 geçişiyle güncellendi (önceki: 8.0.10). QA haftasındaki not: 8.0.x'in son yamaları 8.0.3x'teydi. Güncel yamalar `Microsoft.Data.SqlClient >= 5.1.7` ve `System.Formats.Asn1 >= 8.0.2` gerektiriyor. Snyk'e göre Microsoft.Data.SqlClient'ın 5.1.3 öncesi sürümlerinde yüksek seviyeli bir açık var ("Unprotected Storage of Credentials", 5.1.3'te düzeltildi) |
| Microsoft.EntityFrameworkCore.Tools / Design | 10.0.14 | Yalnızca geliştirme |
| Microsoft.AspNetCore.Mvc.Testing, EF Sqlite | 10.0.14 | Yalnızca test |
| xunit 2.9.3, Test.Sdk 17.14.1, coverlet 6.0.4 | — | Yalnızca test |

**Kesin sonuç için komut** (bu oturumda NuGet'e erişim kapalı olduğu için `qa-kontrol.bat` senin bilgisayarında çalıştırır):

```bat
dotnet list ServiceDesk\ServiceDesk.csproj package --vulnerable --include-transitive
dotnet list ServiceDesk.Tests\ServiceDesk.Tests.csproj package --vulnerable --include-transitive
```

Çıktı `qa-sonuc-*.txt` dosyasının 4. bölümüne yazılır. **"has no vulnerable packages"** dışında bir sonuç çıkarsa önerilen yol, bütün EF Core paketlerini (ve `.config/dotnet-tools.json` içindeki `dotnet-ef`'i) **aynı** 10.0.x yamasına yükseltmek (ör. 10.0.14 → daha yeni bir 10.0.x): aynı ana sürüm, kod değişikliği gerekmez. Sonra `qa-kontrol.bat` tekrar çalıştırılır.

## Kaynaklar

- [OSV — GHSA-rrj2-ph5q-jxw2 / CVE-2025-3573](https://osv.dev/vulnerability/GHSA-rrj2-ph5q-jxw2)
- [GitLab Advisory — CVE-2025-3573](https://advisories.gitlab.com/npm/jquery-validation/CVE-2025-3573/)
- [Snyk — jquery-validation < 1.20.0 XSS](https://security.snyk.io/vuln/SNYK-JS-JQUERYVALIDATION-5952285)
- [OSV — CVE-2024-6531 (Bootstrap 4, geri çekildi)](https://osv.dev/vulnerability/CVE-2024-6531)
- [Snyk — bootstrap](https://security.snyk.io/package/npm/bootstrap)
- [jQuery 3.6.0 güvenlik özeti](https://www.safeguard.sh/resources/blog/jquery-3-6-0-vulnerabilities-guide)
- [Snyk — Microsoft.Data.SqlClient](https://security.snyk.io/package/nuget/microsoft.data.sqlclient)
- [NuGet — Microsoft.EntityFrameworkCore.SqlServer 8.0.29](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.SqlServer/8.0.29)
