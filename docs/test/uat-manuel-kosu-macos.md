# Manuel kullanıcı kabul testi — macOS koşusu

**Tarih:** 3 Aralık 2026 · **Sürüm:** `main` (.NET 10) · **Ortam:** macOS (Apple Silicon), .NET SDK 10.0.401, SQL Server 2022 (Docker, `docker-compose.sqlserver.yml`), Development, Chrome
**Kapsam:** [uat-kabul-testi.md](uat-kabul-testi.md)'deki senaryoların Kullanıcı → Destek → Yönetici zinciriyle gerçek uygulamada, elle koşulması. Otomatik paketteki 96 senaryo ayrıca `dotnet test` ile koşuldu: 1263 test, 1258 geçti, 0 başarısız, 5 atlandı (yalnızca `SERVICEDESK_PERF=1` ile koşan SQL Server performans ölçümleri).

## Kurulum doğrulaması

| Adım | Sonuç |
|---|---|
| `docker compose -f docker-compose.sqlserver.yml up -d` | SQL Server 2022 konteyneri ayağa kalktı |
| `./kurulum.sh` | Model güncel, yeni migration gerekmedi; 34 migration boş veritabanına uygulandı |
| `dotnet run --launch-profile http` | Development; örnek veri üretildi (18 talep) |
| `GET /health` | `Healthy`, `databaseConnected: true`, `pending: 0` |

## Senaryolar

| # | UAT | Rol | Adım | Beklenen | Gerçek sonuç | Durum |
|---|---|---|---|---|---|---|
| 1 | G-01 | Kullanıcı | `user@servicedesk.local` + şifre → Devam et | Kanal seçimi ekranı, oturum henüz açık değil | `/Account/OtpChannel` açıldı, telefon maskeli (`0532 *** ** 33`) | Geçti |
| 2 | G-02 | Kullanıcı, Destek | SMS → Kodu gönder → kod | Rolüne göre yönlendirme | Kullanıcı → `/Portal`, Destek → `/Dashboard`. Development'ta demo kod otomatik yazılıyor (yalnızca yerel istek) | Geçti |
| 3 | P-02 | Kullanıcı | Yeni talep formunu boş gönder | Kayıt oluşmaz, Türkçe zorunlu alan mesajları | Kayıt oluşmadı; mesajlar Türkçe. Alan etiketi "Konu", mesaj "Başlık alanı zorunludur" diyordu → **B-04** | Geçti (düzeltmeden sonra) |
| 4 | P-01 | Kullanıcı | Konu, kategori (Donanım), açıklama + JPG ek → Gönder | Talep no verilir, ek kaydedilir, SLA hedefi hesaplanır | `INC-2026-00019`; ek 54 KB kaydedildi; hedef çözüm 08.12.2026 15:00 (Orta = 24 mesai saati; Perşembe 21:05 açılış → Salı 15:00, mesai 09–18) | Geçti |
| 5 | D-01 | Destek | Talep detayı → Ben alıyorum | Talep personele atanır, geçmişe yazılır | "Talebi üstlendiniz."; geçmiş: Atanmadı → Ayşe Destek; düğme kalktı | Geçti |
| 6 | D-07 | Destek | Kullanıcıya yanıt + 45 dk harcanan süre | Yanıt yazışmaya düşer, efor toplanır | "Yanıtınız talebe eklendi."; toplam efor 45 dk (0,8 saat) | Geçti |
| 7 | D-07 / D-08 | Destek → Kullanıcı | İç not yaz; kullanıcı portalından bak | İç not kullanıcıya görünmez | İç not destek ekranında işaretli; portalda yok. Portalda yanıtın yanında "45 dk" efor etiketi görünüyordu → **B-02** | Geçti (düzeltmeden sonra) |
| 8 | D-05 | Destek | İşleme al → çözüm kodu olmadan Çözüldü | Kaydedilmez, Türkçe mesaj | "Talebi kapatmak için çözüm kodu seçin."; durum İşlemde kaldı | Geçti |
| 9 | D-06 | Destek | Kalıcı çözüm + kök neden → Çözüldü | Talep çözülür, `ResolvedAt` dolar, anket açılır | "Çözüldü"; çözülme 03.12.2026 21:06; portalda anket daveti (17.12.2026'ya kadar) | Geçti |
| 10 | K-12 / K-13 | Kullanıcı | Anketi en düşük puanla doldur | Yanıt kaydedilir; düşük puan kalite kaydı açar | "Değerlendirmeniz alındı. Memnuniyetsizliğiniz kalite kaydı olarak açıldı"; açık uygunsuzluk 12 → 13 | Geçti |
| 11 | Z-02 | Kullanıcı | `/Dashboard` ve `/Tickets/Details/5` adreslerini elle yaz | Yönetim ekranı açılmaz, Türkçe uyarı | Portala yönlendirildi: "Bu sayfaya erişim yetkiniz yok." | Geçti |
| 12 | P-13 | Kullanıcı | `/Portal/Details/9999` | Kayıt bulunamadı ekranı | "Kayıt bulunamadı" sayfası | Geçti |
| 13 | A (chatbot) | Kullanıcı | Destek Asistanı: "VPN bağlantım sürekli kopuyor" | Bilgi bankasından cevap + makale bağlantısı | "VPN bağlantı sorunları" makalesine bağlantılı cevap; geliştirme modu notu | Geçti |
| 14 | Y (SLA) | Yönetici | `/SlaPolicies` | Politika listesi, sürüm numarası | Süreler seed ile aynı (Kritik 4 sa · Yüksek 8 sa · Orta 1 gün · Düşük 3 gün). Sürüm sütunu `v@p.Version` metni basıyordu → **B-01** | Geçti (düzeltmeden sonra) |
| 15 | Y (takvim) | Yönetici | `/SlaCalendars` | Mesai takvimi ve tatiller | Varsayılan Mesai 09:00–18:00, Pzt–Cum, 7 tatil | Geçti |
| 16 | R (birim) | Yönetici | `/Reports/SlaByDepartment` | Birim bazlı uyum | 19 talep, 12 ihlal, %36,8 uyum; ilk yanıt %100,0 | Geçti |
| 17 | R (9.3) | Yönetici | `/Reports/ManagementReview` | Dönem göstergeleri ve karşılaştırma | Varsayılan dönem 01.10–03.12.2026; eksik snapshot günleri ekranda uyarılıyor | Geçti |
| 18 | R-01 | Yönetici | Talepler → CSV / Excel | Ekranla aynı küme, Excel uyumlu | Ekranda 19 kayıt = CSV'de 19 satır; UTF-8 BOM, `;` ayırıcı, 13 sütun | Geçti |
| 19 | Y-20 | Yönetici | Kullanıcılar → Zorla çıkış → `/Audit` | İşlem denetim kaydına düşer | "Zorla çıkış · Yönetici zorla çıkış: Mehmet Kullanıcı (#3), 0 oturum kapatıldı" | Geçti |
| 20 | D-15 | Yönetici | `/Approvals` | Bekleyen değişiklikler, kurallar açıklaması | 4 bekleyen talep; penceresi geçenler için "onay verilemez" uyarısı. Bilgi kutusu koyu temada beyaz çıkıyordu → **B-03** | Geçti (düzeltmeden sonra) |
| 21 | K (bilgi bankası) | Yönetici | `/Knowledge` | Yayındaki makaleler, kullanım sayıları | 4 makale, kategori ve kullanım sayısıyla | Geçti |
| 22 | Y (kullanıcılar) | Yönetici | `/Users` | Kullanıcı listesi, son giriş denemeleri | 3 kullanıcı; son girişler ve giriş denemeleri listeleniyor | Geçti |
| 23 | Tema | Yönetici | Koyu tema → bildirim zili ve kullanıcı menüsü | Bütün yazılar okunur (kontrast ≥ 4.5:1) | Bildirim başlıkları ve kullanıcı adı koyu zemin üstünde neredeyse siyahtı (1,05:1) → **B-05**. Düzeltmeden sonra 35 sayfa + açık menüler + sohbet penceresi otomatik ölçüldü: eşik altı yazı yok | Geçti (düzeltmeden sonra) |
| 24 | Dil | Hepsi | Üst bar → **TR / EN** → giriş, panel, portal, raporlar | Arayüz İngilizceye geçer, kullanıcı verisi değişmez | Giriş ekranı, menüler, KPI kartları, grafik etiketleri, form ipuçları ve doğrulama mesajları İngilizce; talep başlıkları / yorumlar / makale gövdeleri olduğu gibi. 46 sayfanın İngilizce modda taramasında kalan Türkçe metinler yalnızca kullanıcı verisi | Geçti |

**Özet:** 24 senaryo koşuldu · 24 geçti (5'i bulunan hata düzeltildikten sonra) · 0 kaldı. Dört düzeltme, uygulama yeniden derlenip başlatıldıktan sonra aynı ekranlarda tekrar kontrol edildi: SLA sürümü `v1` görünüyor, bilgi kutusu koyu temada temaya uyuyor, portalda efor etiketi yok, boş formda "Konu alanı zorunludur." çıkıyor.

## Bulgular

| No | Ekran | Bulgu | Düzeltme | Gerileme testi |
|---|---|---|---|---|
| B-01 | SLA politikaları (liste, sürüm geçmişi, düzenleme) | Sürüm sütununda numara yerine `v@p.Version` metni. Razor `v@p` yazımını e-posta adresi sanıyor | `v@(p.Version)` | `SlaPolicyScreenTests` |
| B-02 | Portal talep detayı | Destek personelinin girdiği harcanan süre ("45 dk") talep sahibine görünüyordu; efor iç iş kaydı | `_CommentThread`: etiket yalnızca destek / yöneticiye | `PortalEforGizlilikTests` |
| B-03 | Onaylar, onay zinciri kuralları, mesaj kuyruğu, talep detayı | `alert-light` bilgi kutusu koyu temada beyaz kalıyordu | `theme.css`: `.alert-light` temaya bağlandı | — (görsel) |
| B-04 | Yeni talep formu | Etiket "Konu", doğrulama mesajı "Başlık alanı zorunludur" | `Ticket.Title` görünen adı "Konu" | `PortalSmokeTests`, `EkranMetinleriTests` güncellendi |
| B-05 | Bildirim zili, kullanıcı menüsü, boş durumlar, raporlar (koyu tema) | Bootstrap 5.1 açılır menüye ve `text-body` / `text-success` / `code` yardımcılarına sabit renk yazıyor; koyu temada yazılar okunmuyordu (1,05:1 – 4,07:1) | `theme.css`: açılır menü rengi ve bu yardımcılar tema değişkenlerine bağlandı | — (görsel; sayfa taramasıyla ölçüldü) |

Test aracıyla ilgili not: Chrome eklentisinin klavye girdisi bazı Türkçe karakterleri ve bazı tıklamaları iletmedi; bu adımlar sayfa içinden (form gönderimi / değer atama) yapıldı. Uygulama kaynaklı bir sorun değildir.

## Ekran görüntüleri

Bu koşuda alınan ekranlar: [`docs/screenshots/`](../screenshots/README.md)
