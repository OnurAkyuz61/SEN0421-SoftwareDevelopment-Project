# Smoke testleri — izlenebilirlik tablosu

Bu haftanın görev listesindeki her smoke kontrolü için: **neyin**, **hangi testle** doğrulandığı ve elle denemek istenirse adımlar.

- **Otomatik**: `qa-kontrol.bat` (veya `dotnet test`) her çalıştığında koşar. Yeni yazılan testler **kalın**.
- **Elle**: sunum öncesi bir kez tarayıcıda gözle görülmesi gerekenler.

> **Durum notu:** Yeni testler bu ortamda yazıldı ama .NET/NuGet erişimi olmadığı için burada derlenip koşturulamadı. İlk iş `qa-kontrol.bat` çalıştırılıp sonuç dosyasının kontrol edilmesi. Kırılan test varsa hata listesine "QA testi" kaynağıyla yazılır.

## 1. Giriş

| Kontrol | Beklenen | Otomatik test |
|---|---|---|
| Hatalı şifre kilidi | 15 dakikada 5 hatalı denemeden sonra **doğru** şifre de kabul edilmez. Kilit e-posta adresine bağlı, başka hesabı etkilemez. Denetim izine `LockedOut` yazılır | **`GirisVeOturumSmokeTests.Bes_hatali_sifreden_sonra_dogru_sifre_de_kabul_edilmez`**, **`Kilit_diger_hesaplari_etkilemez`** |
| OTP yeniden gönder sınırı (4) | 4 kod gönderilir, 5. istekte kod **gönderilmez**, bekleyen giriş iptal olur ("Çok fazla kod istendi"), denetim izine `OtpSendLimitExceeded` yazılır | **`OtpGonderimSiniriTests.Bir_giriste_en_fazla_dort_kod_gonderilir_besincide_giris_iptal_olur`**, **`Son_gonderilen_kod_ile_giris_tamamlanir`** |
| Tekrar gönder bekleme süresi (30 sn) | Süre dolmadan yeni kod üretilmez | `KalanUatSenaryolariTests.G04_…` |
| Hatalı kod sınırı (5) | 5 hatalı denemeden sonra kod geçersiz olur | `KalanUatSenaryolariTests.G03_…` |
| Kodun süresi (5 dk) | Süresi dolan kod reddedilir | `KalanUatSenaryolariTests.G05_…` |
| Oturum zaman aşımı uyarısı | 30 dk boşta kalan oturum için 2 dk kala uyarı penceresi | `KalanUatSenaryolariTests.G09_…` · **Elle:** `appsettings.Development.json`'a `"Auth": {"IdleTimeoutMinutes": 3}` yazıp 1 dk bekleyin |
| 8 saatlik mutlak süre | İşlem yapılsa bile girişten 8 saat sonra oturum kapanır ve giriş ekranı nedenini söyler | **`MutlakOturumSuresiTests.Mutlak_sure_dolunca_islem_yapilsa_bile_oturum_kapanir`** (süre 0'a çekilerek). Değerin 8 olduğu: **`Oturum_ve_OTP_ayarlari_teslim_edilen_degerlerdedir`** |
| Dönüş adresi | Girişten sonra istenen sayfaya, yalnızca site içine dönülür | `LoginOtpFlowTests.Giris_sonrasi_donus_adresine_gidilir`, **`GuvenlikTaramasiTests.Giris_returnUrl_ile_baska_siteye_gonderilmez`** |

## 2. Hesap şifre politikası

| Kontrol | Beklenen | Otomatik test |
|---|---|---|
| Karmaşıklık | En az 8 karakter, büyük + küçük harf, rakam ve özel karakter | `PasswordRulesTests`, **`SifrePolitikasiSmokeTests.Zayif_sifre_profilden_kaydedilemez`** (5 ihlal türü), **`Guclu_sifre_kaydedilir_ve_yeni_sifreyle_giris_yapilir`** |
| Son 5 şifre | Son 5 şifre tekrar kullanılamaz | `KalanUatSenaryolariTests.G10_…` (sıfırlama yolu), **`Mevcut_sifre_profilden_yeniden_konamaz`** (profil yolu) |
| 90 gün | 90 günü geçen şifrede profil dışındaki bütün sayfalar `/Profile`'a yönlenir, değişince kilit kalkar | `PasswordRulesTests` (gün hesabı), **`Doksan_gunu_gecen_sifre_yenilenmeden_baska_sayfa_acilmaz`**, **`Doksan_gunu_gecmeyen_sifre_engellenmez`** |
| İlk girişte değiştirme | `MustChangePassword` olan hesap şifresini değiştirmeden panele giremez | **`Ilk_giriste_sifre_degistirilmeden_panel_acilmaz`** |
| Sıfırlama bağlantısı süresi | Bağlantı 1 saat geçerli, süresi dolunca "geçersiz veya süresi dolmuş" mesajı çıkar | `PasswordRulesTests` (temizlik), **`Suresi_dolan_sifirlama_baglantisi_kabul_edilmez`** · tek kullanımlık: `G08_…` |

## 3. Oturum

| Kontrol | Beklenen | Otomatik test |
|---|---|---|
| Eşzamanlı oturum (MaxConcurrentSessions = 1) | İkinci girişte ilk tarayıcı bir sonraki isteğinde `?reason=concurrent` ile giriş ekranına düşer, DB'de tek oturum kalır | **`GirisVeOturumSmokeTests.Ikinci_giris_ilk_oturumu_dusurur`** |
| Yönetici zorla çıkış (ForceLogout) | Hedefin bütün oturumları kapanır, hesap pasifleşmez (yeniden girebilir), denetim kaydı düşer. Destek personeli bu işlemi yapamaz | **`Yonetici_zorla_cikis_yapinca_kullanici_bir_sonraki_istekte_duser`**, **`Destek_personeli_zorla_cikis_yapamaz`** |

## 4. Bildirim kuyruğu

| Kontrol | Beklenen | Otomatik test |
|---|---|---|
| MessageQueueWorker | E-posta / SMS istek içinde değil, worker'da gönderilir | `BackgroundJobTimingTests` (zamanlama), **`BildirimSmokeTests.Kapatilan_kanal_icin_…`** (dispatcher gerçekten gönderiyor) |
| Başarısız gönderimin yeniden denenmesi | 1. hatada ~60 sn sonra tekrar; zamanı gelmeden denenmez; 5. hatada "başarısız" | `NewFeatureTests.Yeniden_deneme_ustel_…`, **`MesajKuyruguSmokeTests.Basarisiz_gonderim_yeniden_denenir_sinirda_basarisiz_olur_yonetici_yeniden_kuyruga_alir`** |
| Yönetici kuyruk ekranı | Başarısız kayıt `/MessageQueue?state=failed`'da görünür, "Yeniden dene" sonrası gönderilir, destek personeli ekranı açamaz | aynı test + **`Destek_personeli_kuyruk_ekranini_acamaz`** |

## 5. Onay akışı

| Kontrol | Beklenen | Otomatik test |
|---|---|---|
| Yüksek riskli değişiklik zinciri | Çok adımlı onay; aynı kişi zinciri tek başına tamamlayamaz; destek nihai onayı veremez | `ApprovalPolicyTests` (11 kural), `NewFeatureTests.Zincir_kurali_…`, `KalanUatSenaryolariTests.D15_…` (uçtan uca) |
| CAB kaydı | Yüksek riskte nihai onay CAB kaydı ister | `NewFeatureTests.Yuksek_risk_nihai_onay_CAB_kaydi_ister` |
| Vekalet | Vekil, veren adına nihai onay verir; vekaletsiz veremez; aynı turda iki kez sayılmaz | `NewFeatureTests.Vekil_…` (3 test) |
| Hatırlatma | 24 saatte bir, eşikte | `NewFeatureTests.Onay_hatirlatma_zamani`, `BackgroundJobTimingTests.Onay_hatirlatmasi_…` (4 test) |
| Reddedileni düzeltip yeniden gönderme | Sınıra (3) kadar; önceki turun onayları sayılmaz | `NewFeatureTests.Reddedilen_talep_sinira_kadar_…`, `Onceki_turun_onaylari_…` |
| Uygulama penceresi dışı onay | Pencere geçtiyse onay engellenir (red serbest) | `NewFeatureTests.Pencere_gectiyse_onay_engellenir_red_serbest`, `Pencere_zorunluysa_…` |

**Elle (sunum provası):** Kullanıcı olarak "Değişiklik" talebi aç → Destek olarak risk = Yüksek, plan penceresi gir → Destek 1. onay → Yönetici CAB alanlarını doldurmadan onaylamayı dene (engellenmeli) → CAB doldur, onayla → ikinci yönetici hesabıyla red + gerekçe → Kullanıcı düzeltip yeniden gönder.

## 6. Eskalasyon

| Kontrol | Beklenen | Otomatik test |
|---|---|---|
| SlaMonitorService ile otomatik eskalasyon | SLA'sı 3 saat önce dolan talep: ihlal işaretlenir, seviye 1 (0 dk) ve seviye 2 (120 dk) uygulanır, öncelik yükselir, SLA ihlali + eskalasyon bildirimi gider, ikinci turda tekrar uygulanmaz | `BackgroundJobTimingTests` (eşikler), `NewFeatureTests.Eskalasyon_…`, **`EskalasyonSmokeTests.Sla_asilan_talep_otomatik_eskale_edilir_ve_bildirim_gider`**, **`Suresi_dolmamis_talep_eskale_edilmez`** |
| Manuel eskalasyon | Gerekçe 5–250 karakter; kayıt "manuel"; denetim izi | **`Manuel_eskalasyon_gerekce_ister_ve_manuel_kayit_olusturur`**, **`Cozulmus_talep_manuel_eskale_edilemez`** |
| Eskalasyon kuralları | Ekran yalnızca yöneticiye açık | **`Eskalasyon_kurallari_ekrani_yalnizca_yoneticiye_acilir`** |
| Eskalasyon raporu | Ekranda ve CSV'de listelenir | **`Sla_asilan_talep_…`** (rapor + CSV), `KalanUatSenaryolariTests.R08_…` |

## 7. Hizmet kataloğu

| Kontrol | Beklenen | Otomatik test |
|---|---|---|
| `applyServiceItem` otomatik dolum | Seçenek kategori / öncelik / tür verisini taşır | **`KatalogSmokeTests.Hizmet_secimi_icin_otomatik_doldurma_verisi_formda_bulunur`** · **Elle:** Portal → Yeni talep → hizmet seç → kategori ve öncelik değişmeli |
| Sunucu tarafı aynı kural | JavaScript kapalıyken de kategori / öncelik / ekip hizmetten gelir | `PortalSmokeTests.P03c_…`, **`Hizmet_secilince_kategori_oncelik_ve_ekip_sunucuda_doldurulur`** |
| Pasif kalem | Sunucu reddeder: `"X" hizmeti artık kullanılmıyor (pasif). Listeden başka…` | **`Pasif_hizmet_kalemi_ile_talep_acilmaz_ve_nedeni_soylenir`** (**düzeltildi:** önceden "Geçerli bir hizmet seçin.") |
| Silinmiş kalem | `Seçtiğiniz hizmet bulunamadı; kaldırılmış olabilir…` | **`Olmayan_hizmet_kalemi_…`** |

## 8. Bildirim tercihleri ve özet

| Kontrol | Beklenen | Otomatik test |
|---|---|---|
| Tercihler kaydedilir | Profil → tür bazında uygulama içi / e-posta / SMS + günlük özet | **`BildirimSmokeTests.Kapatilan_kanal_icin_bildirim_uretilmez_acilan_kanal_gonderilir`**, **`Eposta_kapatilinca_eposta_kuyruga_girmez`** |
| Dispatcher tercihe uyar | Kapalı kanalda kayıt üretilmez, açık kanal gönderilir | aynı testler |
| Kritik bildirim kapatılamaz | SLA ihlali / eskalasyon / onay bekleyen: form kurcalanıp "kapalı" gönderilse bile uygulama içi kayıt düşer, ekranda kutu kilitli | **`Kritik_bildirim_tercihle_kapatilamaz_form_kurcalansa_bile`** (3 tür), **`Profil_ekraninda_kritik_turlerin_kutusu_kilitli_gorunur`** · Sonuç: **kapatılamıyor ✅**, düzeltme gerekmedi. E-posta kanalı tasarım gereği kişisel tercih, bkz. güvenlik incelemesi |
| Günlük özet (DailyDigestService) | Açık kullanıcıya günde bir kez, kapalıya hiç; içerik açık talepleri listeler | `BackgroundJobTimingTests.Gunluk_ozet_…`, **`Gunluk_ozet_acik_kullaniciya_gunde_bir_kez_kapali_kullaniciya_hic_gitmez`** |
| UnreadCountCache | Yeni bildirim ve "okundu" sonrası sayaç 60 sn beklemeden güncellenir | **`Okunmamis_sayaci_yeni_bildirimde_ve_okununca_hemen_guncellenir`** |

## 9. Canlıya hazırlık

| Kontrol | Otomatik test |
|---|---|
| Production'da DevLogin kapalı (belirteçli / belirteçsiz 404) | **`CanliOrtamTests.DevLogin_…`** (2 test, 5 durum) |
| Production'da DevDataSeeder çalışmaz | **`CanliOrtamTests.Ornek_veri_uretilmedi`** |
| Production'da demo OTP kodu ekranda yok | **`Kod_ekraninda_demo_kod_gosterilmez`** |
| Oturum çerezi Secure / HttpOnly / SameSite | **`Oturum_cerezi_guvenli_ve_HttpOnly`** |
| Eksik yapılandırmada uygulama açılmaz | **`QaBirimTests.Baglanti_dizesi_yoksa_…`**, **`LocalDB_canli_ortamda_hata_sayilir`** |
| /health | **`HealthUcuTests`**, **`CanliOrtamTests.Health_…`** |
| Hata sayfası takip no ↔ günlük dosyası | **`HataIzlemeKoduTests`** |
| Final demo verisi sabit | **`DemoVeriSabitlemeTests`** (hesaplar, şifreler, 18 talep, senaryo çeşitliliği, ikinci çalıştırmada çoğalmama) |
| Migration zinciri boş DB'de + model farkı | `qa-kontrol.bat` 6. adım |
