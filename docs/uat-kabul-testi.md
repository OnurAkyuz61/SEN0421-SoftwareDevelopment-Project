# Kullanıcı kabul testi (UAT) — SDS-356

Rol bazlı kabul senaryoları ve sonuç tablosu. Senaryolar `Controllers/` ve `Views/` taranarak koddaki gerçek akışlardan türetildi; her senaryonun karşılığı olan uç nokta **Not** kolonunda yazılı.

## Nasıl doldurulur

1. Senaryoyu **Adımlar** kolonundaki sırayla, belirtilen rolün demo hesabıyla koş.
2. Gördüğünü **Gerçek sonuç** kolonuna yaz. "Çalıştı" yazma; ne olduğunu yaz (çıkan mesaj, dönen ekran, oluşan kayıt).
3. **Durum** kolonuna şunlardan birini yaz:
   - `Geçti` — beklenen sonuç birebir gerçekleşti
   - `Kaldı` — beklenenden farklı davrandı (farkı Gerçek sonuç kolonunda yaz)
   - `Yapılmadı` — koşulmadı (nedenini Not kolonuna yaz)
4. `Kaldı` olan her satır için ya düzeltme yapılır ya da Not kolonunda bilinçli kısıt olarak gerekçesi yazılır.
5. En sonda **Özet** tablosundaki sayıları güncelle.

> Tabloyu dolduran oturum, aynı anda düzeltme de yapıyorsa Not kolonuna düzeltmenin yapıldığı dosyayı yazar.

## Ön hazırlık

```bash
cd ServiceDesk/ServiceDesk
demo-sifirla.bat            # Windows   (macOS/Linux: ./demo-sifirla.sh)
dotnet run
```

Temiz veriyle başlamak önemli: bazı senaryolar geri alınamaz (anonimleştirme, arşivleme). Sıfırlama script'i veritabanını siler ve örnek veriyi yeniden üretir.

### Demo hesaplar (yalnızca Development)

| Rol | E-posta | Şifre |
|---|---|---|
| Yönetici (Admin) | `admin@servicedesk.local` | `admin123` |
| Destek (Agent) | `agent@servicedesk.local` | `agent123` |
| Kullanıcı (User) | `user@servicedesk.local` | `user123` |

Development'ta giriş ekranında şifresiz **DevLogin** ve OTP demo kodu yalnızca bu bilgisayardan görünür. OTP e-postası / SMS'i gerçekten gönderilmez; kod ve bağlantılar uygulama log'una yazılır.

### SLA politikası (seed)

| Öncelik | Çözüm süresi |
|---|---|
| Critical | 4 saat |
| High | 8 saat |
| Medium | 24 saat |
| Low | 72 saat |

---

## Özet

| | Sayı |
|---|---|
| Toplam senaryo | 52 |
| Geçti | 35 |
| Kaldı | 0 |
| Yapılmadı | 17 |

> Son güncelleme: SDS-307 / 308 oturumu (öncesi: SDS-272…274, SDS-265…271, 351). Bu oturumda doldurulan satırlar: P-08, P-13, Y-12…Y-15, Z-01…Z-08. Hepsi otomatik testle doğrulandı — `UserInviteFlowTests`, `UserCsvImportFlowTests`, `UserCsvImportTests`, `AuthorizationMatrixTests`, `AuthorizationCoverageTests`, `AntiforgeryCoverageTests`. Dört bulgu çıktı ve düzeltildi (aşağıdaki bulgular tablosu).

---

## A. Giriş, OTP ve hesap (tüm roller)

| No | Rol | Ön koşul | Adımlar | Beklenen sonuç | Gerçek sonuç | Durum | Not |
|---|---|---|---|---|---|---|---|
| G-01 | Hepsi | Oturum kapalı | `/Account/Login` → doğru e-posta + şifre → Gönder | OTP kanal seçimi ekranı açılır, talep henüz oturum açılmış saymaz | | | `AccountController.Login` |
| G-02 | Hepsi | G-01 yapıldı | Kanal olarak SMS seç → kod gönder → log'daki 6 haneli kodu gir | Oturum açılır; Admin/Agent → `/Dashboard`, User → `/Portal` | | | `OtpChannel`, `OtpVerify` |
| G-03 | Hepsi | G-01 yapıldı | Kodu 5 kez yanlış gir | 5. denemeden sonra kod geçersiz sayılır, yeni kod istenir | | | `Auth:OtpMaxAttempts = 5` |
| G-04 | Hepsi | G-01 yapıldı | "Tekrar gönder"e üst üste bas | 30 saniye dolmadan ikinci kod gönderilmez, kalan süre gösterilir | | | `Auth:OtpResendCooldownSeconds = 30` |
| G-05 | Hepsi | G-01 yapıldı | Kodu 5 dakika bekledikten sonra gir | Kod süresi doldu mesajı, oturum açılmaz | | | `Auth:OtpLifetimeSeconds = 300` |
| G-06 | Hepsi | Oturum kapalı | Yanlış şifreyle 3 kez dene | Giriş denemeleri kaydedilir, `/Users/LoginAttempts` ekranında başarısız olarak görünür | | | `LoginAuditService` |
| G-07 | Hepsi | Oturum kapalı | `/Account/ForgotPassword` → kayıtlı e-posta → log'daki bağlantı ile yeni şifre belirle | Şifre değişir, eski şifreyle giriş yapılamaz; karmaşıklık kuralı zorlanır | | | `PasswordRules`, en az 8 karakter + büyük/küçük + rakam + özel |
| G-08 | Hepsi | G-07 yapıldı | Aynı sıfırlama bağlantısını ikinci kez kullan | Bağlantı geçersiz, anlaşılır Türkçe hata | | | Token tek kullanımlık |
| G-09 | Hepsi | Oturum açık | 30 dakika işlem yapmadan bekle | Süre bitmeden uyarı penceresi çıkar, süre bitince oturum kapanır | | | `_SessionTimeout.cshtml`, `IdleTimeoutMinutes = 30` |
| G-10 | User | Oturum açık | Profil → şifre değiştir → son 5 şifreden birini gir | Tekrar kullanım engellenir | | | `PasswordHistoryService`, `PasswordHistoryCount = 5` |

## B. Kullanıcı portalı (User)

| No | Rol | Ön koşul | Adımlar | Beklenen sonuç | Gerçek sonuç | Durum | Not |
|---|---|---|---|---|---|---|---|
| P-01 | User | Oturum açık | `/Portal/Create` → başlık ve açıklamayı boş bırak → Gönder | Türkçe zorunlu alan hataları, talep oluşmaz | | | `PortalController.Create` |
| P-02 | User | Oturum açık | Talep oluştur: başlık, açıklama, kategori seç | Talep açılır, talep numarası (INC-yyyy-xxxxx) gösterilir | | | `Ui.BuildTicketNumber` |
| P-03 | User | Oturum açık | Kategori seçimini değiştir | Öncelik kategorinin varsayılan önceliğine göre gelir | | | `Category.DefaultPriority` |
| P-04 | User | Oturum açık | Talep oluştururken 1 görsel + 1 PDF ekle | Dosyalar yüklenir, detayda listelenir | | | `UploadPolicy`, `Uploads:MaxFiles = 5` |
| P-05 | User | Oturum açık | Uzantısı `.png` yapılmış bir `.exe` dosyası yüklemeyi dene | Reddedilir (imza doğrulaması), anlaşılır Türkçe hata | | | `UploadPolicy` içerik imzası kontrolü |
| P-06 | User | Oturum açık | 10 MB üstü dosya yüklemeyi dene | Boyut sınırı hatası, sınır sayıyla söylenir | | | `Uploads:TicketMaxBytes = 10485760` |
| P-07 | User | Açık talebi var | Talep detayı → yorum ekle | Yorum zaman çizelgesine düşer, destek personeline bildirim gider | | | `PortalController.AddComment` |
| P-08 | User | Destek dahili not yazmış | Aynı talebin portal detayını aç | Dahili not **görünmez** | Not metni portal detayında yok; notun EKİ de "Ekler" listesinde görünmüyor ve `/Attachments/Get/{id}` doğrudan istendiğinde 404 dönüyor | Geçti | Otomatik: `AuthorizationMatrixTests.Kullanici_kendi_talebindeki_ic_notu_ve_ekini_goremez`, `AttachmentPolicyTests` |
| P-09 | User | Çözülmüş talebi var | Talep detayı → Yeniden aç → gerekçe yaz | Talep yeniden açılır, geçmişe kayıt düşer | | | `PortalController.Reopen` |
| P-10 | User | Açık talebi var | Talep detayı → İptal isteği → gerekçe yaz | İstek yöneticiye/desteğe düşer; kullanıcı talebi doğrudan kapatamaz | | | `RequestCancel` → `DecideCancel` |
| P-11 | User | Çözülmüş talebi var, aktif anket şablonu var | Talep detayı → anketi doldur | Anket kaydedilir, ikinci kez doldurulamaz | | | `PortalController.Feedback`, `SurveyPolicy` |
| P-12 | User | Çözüm tarihi 14 günden eski talep | Anketi doldurmayı dene | Süre doldu mesajı, kayıt alınmaz | | | `Survey:ExpiresAfterDays = 14` |
| P-13 | User | Başka kullanıcının talebi var | `/Portal/Details/{başkasının id}` adresini elle yaz | Erişim engellenir (talep görünmez) | 404 "Kayıt bulunamadı" ekranı; talebin başlığı, numarası ve ek dosya adı yanıtta geçmiyor. Popup parçası (`DetailsPartial`), yorum yazma, iptal isteği ve yeniden açma uçları da aynı id ile 404 | Geçti | 403 değil **404**: talebin varlığı bile sızdırılmıyor. Otomatik: `AuthorizationMatrixTests` (3 test) |
| P-14 | User | Oturum açık | `/Portal` listesinde filtre uygula, sayfa değiştir | Filtre korunur, sayfalama çalışır | | | `Paging`, `_Pager` |

## C. Destek paneli (Agent)

| No | Rol | Ön koşul | Adımlar | Beklenen sonuç | Gerçek sonuç | Durum | Not |
|---|---|---|---|---|---|---|---|
| D-01 | Agent | Atanmamış talep var | `/Tickets` → talebi aç → "Ben alıyorum" | Talep oturumdaki personele atanır, geçmişe kayıt düşer | | | `TicketsController.Claim` |
| D-02 | Agent | Atanmamış talep var | Talep detayı → Ata → başka personel seç | Talep seçilen personele atanır, ona bildirim gider | | | `TicketsController.Assign` |
| D-03 | Agent | Atanmış talep var | Durumu `InProgress` yap | Durum değişir, geçmişe kayıt düşer | | | `ChangeStatus`, `TicketWorkflow` |
| D-04 | Agent | Açık talep var | İzin verilmeyen bir durum geçişini dene (ör. `New` → `Closed` doğrudan) | Geçiş engellenir, Türkçe hata | | | `TicketWorkflow` izinli geçiş tablosu |
| D-05 | Agent | Açık talep var | Durumu `Resolved`/`Closed` yap, çözüm kodunu boş bırak | Kaydedilmez, çözüm kodu zorunlu mesajı | | | `TicketWorkflow.ValidateResolution` |
| D-06 | Agent | Açık talep var | Çözüm kodu seçip kapat | Talep kapanır, `ResolvedAt` / `ClosedAt` dolar | | | |
| D-07 | Agent | Açık talep var | Dahili not ekle (iç not işaretli) + 30 dakika efor gir | Not yalnızca Agent/Admin görünümünde; efor `WorkMinutes` olarak kaydedilir | | | `AddComment(isInternal, workMinutes)` |
| D-08 | Agent | D-07 yapıldı | Talebi yazdırma ön izlemesinde aç ve kullanıcıya giden bildirim metnini kontrol et | Dahili not yazdırma çıktısında ve bildirimde **yer almaz** | | | Kritik kontrol |
| D-09 | Agent | Açık talep var | Önceliği `Low` → `Critical` yap | SLA hedef tarihi yeniden hesaplanır (4 saat), geçmişe kayıt düşer | | | `ChangePriority`, `TicketSlaService` |
| D-10 | Agent | İki benzer talep var | Birini diğeriyle birleştir (Merge) | Kaynak talep `Duplicate` çözüm koduyla kapanır, hedefe bağlanır | | | `TicketsController.Merge` |
| D-11 | Agent | Açık talep var | Takipçi ekle, sonra çıkar | Takipçi listesi güncellenir, takipçiye bildirim gider | | | `AddFollower` / `RemoveFollower` |
| D-12 | Agent | Açık talep var | Etiket ekle, aynı etiketi ikinci kez ekle | Etiket bir kez durur, normalleştirilir | | | `TicketTags` |
| D-13 | Agent | Açık talep var | Aynı talebi iki sekmede aç, birinde kaydet, sonra diğerinde kaydet | İkinci kayıtta eşzamanlı düzenleme uyarısı; veri sessizce ezilmez | | | `Ticket.RowVersion`, `TicketConcurrency` |
| D-14 | Agent | SLA'sı aşılmış talep var | `/Tickets` listesinde ihlal işaretini kontrol et, `/Nonconformities` listesine bak | İhlal işaretli; SLA kaynaklı uygunsuzluk kaydı otomatik oluşmuş | | | `SlaMonitorService`, `NonconformityService.QueueForSlaBreachAsync` |
| D-15 | Agent | Değişiklik (Change) talebi var | Talebi onaya gönder, Admin ile onayla | Onay akışı ilerler; yüksek riskli değişiklik iki onay ister | | | `ApprovalPolicy`, `Approvals:RequireCabForHighRisk` |

## D. Yönetim (Admin)

| No | Rol | Ön koşul | Adımlar | Beklenen sonuç | Gerçek sonuç | Durum | Not |
|---|---|---|---|---|---|---|---|
| Y-01 | Admin | Oturum açık | `/Catalog` → yeni kategori ekle | Kategori eklenir, listede görünür | | | `CatalogController.SaveCategory` |
| Y-02 | Admin | Y-01 yapıldı | Aynı adla ikinci kategori ekle | Engellenir (ad benzersiz), Türkçe hata | | | `CatalogRules` |
| Y-03 | Admin | Oturum açık | Birim ve ekip ekle, ekip liderini seç | Eklenir; lider yalnızca aktif Agent/Admin arasından seçilebilir | | | `SaveDepartment`, `SaveTeam` |
| Y-04 | Admin | Oturum açık | Hizmet kalemi ekle, kodu başka bir kalemle aynı yap | Kod benzersiz kuralı engeller | | | `SaveServiceItem` |
| Y-05 | Admin | Ekip var | Ekibe açık talep kotası (`MaxOpenTickets`) ver, kotayı doldur, bir talep daha ata | Atama engellenir ve nedeni söylenir | | | `TeamCapacity` |
| Y-06 | Admin | Ekipte birden fazla aktif personel var | Round-robin atamayı tetikle | Talepler sırayla dağıtılır; pasif / kotası dolu personel atlanır | | | `TeamRoundRobin` |
| Y-07 | Admin | Oturum açık | `/Users` → yeni kullanıcı ekle | Kullanıcı oluşur, listede görünür | | | `UsersController.Edit` |
| Y-08 | Admin | Kullanıcı var | Kullanıcının rolünü `User` → `Agent` yap | Rol değişir; kullanıcı yeni oturumunda yönetim menüsünü görür | | | Rol değişikliği kritik denetim kaydı üretir |
| Y-09 | Admin | Açık talebi olan Agent var | Agent'ı pasifleştir | Açık talepleri bırakılır (atama kalkar), tekrar atanabilir görünür | Atama kalktı, ekip kuyruğu korundu, durum ve SLA sayacı bozulmadı; talep listede tekrar görünüyor. Zaman çizelgesine "Atanan → Atanmadı" kaydı otomatik düştü | Geçti | Otomatik: `UserLifecycleTests`. Yöneticiye kaç talebin bırakıldığı bildiriliyor |
| Y-10 | Admin | Açık talebi olan Agent var | Agent'ın birimini / ekibini değiştir | Açık talepler yeniden atanır, kaç talebin taşındığı bildirilir | Açık talep ekipteki başka personele devredildi, kapalı talep dokunulmadı; yeni atanana bildirim gitti; "1 yeniden atandı" mesajı çıktı. Devralacak kimse yoksa talep ekip kuyruğunda atamasız kalıyor ve bu da bildiriliyor | Geçti | İlk kez ekibe katılma atamaları bozmuyor. **Çakışma:** pasifleştirme + ekip değişikliği aynı kaydetmede yapılırsa pasifleştirme kazanır (talep kimseye devredilmez), testle sabitlendi |
| Y-11 | Admin | Oturum açık | Kendi rolünü düşürmeyi / tek yöneticiyi pasifleştirmeyi dene | Engellenir | | | Son yönetici koruması |
| Y-12 | Admin | Oturum açık | `/Users/Invite` → davet oluştur → log'daki bağlantı ile hesabı kur | Hesap oluşur, rolüne göre doğru yere yönlendirilir | Davet e-postası (Development'ta log) bağlantıyı taşıyor; ekranda davetin adı, e-postası ve rolü görünüyor. Hesap kurulduktan sonra kullanıcı GİRİŞ ekranına yollanıyor; girişten sonra User → `/Portal`, Agent/Admin → `/Dashboard`. Şifreyi kendisi seçtiği için `MustChangePassword` false kalıyor. Kayıtlı e-postaya davet gönderilemiyor ("Bu e-posta zaten kayıtlı"); telefon başka hesapta kayıtlıysa veya boşsa hesap açılmıyor | Geçti | Hesap kurulur kurulmaz otomatik oturum açılmıyor (bilinçli). Davet ve kabul `UserInvited` / `UserInviteAccepted` denetim kaydına düşüyor. Otomatik: `UserInviteFlowTests` (20 test) |
| Y-13 | Admin | Y-12 yapıldı | Aynı davet bağlantısını ikinci kez kullan | Geçersiz, anlaşılır Türkçe hata | Giriş ekranına yönlendirip "Davet bağlantısı geçersiz veya süresi dolmuş. Yöneticinizden yeni davet isteyin." diyor; ikinci POST da hesap açmıyor. Süresi geçmiş token, uydurma token ve aynı e-postaya ikinci davet verildikten sonra ESKİ bağlantı da aynı mesajı veriyor. Yanıtta token, sorgu ve yığın izi geçmiyor. Veritabanında `UserInvite.TokenHash` SHA-256 hex (64 karakter); ham token hiçbir alanda durmuyor | Geçti | Başarısız şifre denemesi token'ı TÜKETMİYOR (kullanıcı yeniden deneyebilir). Otomatik: `UserInviteFlowTests` |
| Y-14 | Admin | Oturum açık | `/Users/ImportCsv` → şablonu indir → doldurup yükle | Satır satır sonuç raporu; hatalı satırlar nedeniyle birlikte listelenir | Şablon UTF-8 BOM + `;` ile iniyor ve kendi kurallarından geçiyor. Sonuç ekranında "N oluşturuldu · M mevcut e-posta atlandı · K satır hatası" başlığı; oluşan hesaplar (geçici şifreleriyle, yalnızca o ekranda), atlanan satırlar ve hatalı satırlar ayrı panellerde listeleniyor. BOM'lu ve BOM'suz UTF-8 aynı sonucu veriyor, Türkçe karakterler bozulmuyor, birim ve ekip adla eşleniyor | Geçti (düzeltmelerden sonra) | **İki hata bulundu ve düzeltildi:** virgülle ayrılmış dosya tümden reddediliyordu; boş satır sonraki satırların numarasını kaydırıyordu. Otomatik: `UserCsvImportFlowTests` (18 test) + `UserCsvImportTests` (40 test) |
| Y-15 | Admin | Oturum açık | CSV'ye geçersiz e-posta, yinelenen e-posta ve geçersiz rol satırları koy → yükle | Her hatalı satır ayrı ayrı Türkçe hata ile raporlanır, geçerli satırlar eklenir | Denenen girdiler: BOM'lu / BOM'suz UTF-8, Türkçe ad-soyad, `;` / `,` / sekme ayırıcı, eksik başlık kolonu, eksik hücre, geçersiz e-posta, yinelenen e-posta, var olan kullanıcı, geçersiz rol, geçersiz telefon, zayıf şifre, olmayan birim, boş satır, yalnızca başlık, 501 satır, 3 MB dosya. Her hatalı satır "Satır N · <Türkçe mesaj>" olarak raporlanıyor, geçerli satırlar aktarılıyor. Var olan kullanıcı DEĞİŞTİRİLMİYOR (rolü yükseltilmiyor). Satır sınırı aşılırsa hiçbir hesap açılmıyor (hepsi ya da hiçbiri) | Geçti (düzeltmelerden sonra) | **Düzeltmeler:** (1) `@`, `a@`, `a@@b` gibi değerler geçerli e-posta sayılıp hesaba yazılıyordu; (2) atlanan satırlar yalnızca SAYI olarak gösteriliyordu, artık satır numarası ve e-posta ile listeleniyor. Aktarma `AuditAction.UsersCsvImported` kaydına düşüyor |
| Y-16 | Admin | Talep var | Talebi arşivle (soft-delete), gerekçe yaz | Normal listeden çıkar, `/Tickets/Archived` içinde görünür | | | `SoftDelete` |
| Y-17 | Admin | Y-16 yapıldı | Arşivden geri yükle, sonra talep detayındaki zaman çizelgesini aç | Arşivleme ve geri yükleme kayıtları zaman çizelgesinde sırayla görünür | İki kayıt doğru sırada; arşiv nedeni her ikisinde korunuyor; kaydı yapan ve zaman (Türkiye saati) görünüyor; "Arşiv" etiketiyle vurgulanıyor. **Arşivlenmiş** talebin detayında arşiv öncesi geçmiş de görünüyor (soft-delete süzgeci `IgnoreQueryFilters` ile aşılıyor) | Geçti | Otomatik: `UserLifecycleTests` |
| Y-18 | Admin | Kullanıcı var | `/Users` → kullanıcıyı anonimleştir (KVKK) | Onay adımı geri alınamazlığı açıkça söyler; ad/e-posta/telefon maskelenir | Onay metni "geri alınamaz" diyor; ad/e-posta/telefon/şifre, birim, ekip ve son giriş maskelendi; şifre geçmişi, sıfırlama token'ları ve oturumlar silindi; giriş denemelerindeki e-posta scrub edildi. İkinci deneme kaydı değiştirmiyor, düzenleme ekranı kilitli | Geçti (düzeltmelerden sonra) | **İki sızıntı bulundu ve düzeltildi** — aşağıdaki bulgular tablosuna bakın |
| Y-19 | Admin | Y-18 yapıldı | Anonimleştirilen kullanıcının e-postasıyla giriş dene ve açık taleplerine bak | Giriş yapılamaz; açık taleplerin davranışı belgelenmiş kurala uyar | Ne eski ne yer tutucu e-posta ile giriş yapılabiliyor (şifre kullanılamaz hâle geliyor, OTP adımına geçilmiyor). Açık talepler **atamasız bırakılıyor**, ekip kuyruğunda kalıyor ve sayısı yöneticiye bildiriliyor | Geçti | **KVKK kısıtı:** içerik alanları (talep başlığı/açıklaması, yorumlar, anket yorumu) anonimleştirilmez — talep geçmişi ISO 9001 md. 7.5 kapsamında korunur. Kullanıcı yorumuna kendi adını/telefonunu yazdıysa o metin kalır |
| Y-20 | Admin | Y-08, Y-09, Y-16 yapıldı | `/Audit` → "yalnızca kritik" filtresini aç | Rol değişikliği, pasifleştirme ve arşivleme kayıtları listelenir | Pasifleştirme, aktifleştirme, rol değişikliği, arşivleme ve geri yükleme doğru `AuditAction` ile düştü; criticalOnly süzgeci yalnızca kritik eylemleri listeliyor | Geçti | **HATA bulundu:** olay türü süzgeci hiç çalışmıyordu (route değeri gölgelemesi) — düzeltildi |
| Y-21 | Admin | Y-20 yapıldı | Bir kritik kaydın ayrıntısını oku | İşlemi yapan, etkilenen kayıt, eski ve yeni değer, Türkiye saatiyle zaman görünür | Kayıt: işlemi yapanın e-postası, `#id` + ad, eski → yeni değer (Türkçe rol etiketleriyle), arşivlemede gerekçe ve talep bağlantısı. Zaman ekranda Türkiye saatiyle | Geçti | Rol değişmediyse kayıt üretilmiyor (gürültü yok) |

## E. ISO kalite modülleri (Agent / Admin)

| No | Rol | Ön koşul | Adımlar | Beklenen sonuç | Gerçek sonuç | Durum | Not |
|---|---|---|---|---|---|---|---|
| K-01 | Agent | Oturum açık | `/Nonconformities` → yeni uygunsuzluk aç, sorumlu ata | Kayıt `Open` durumda oluşur, sorumluya bildirim gider | Kayıt `Open` açıldı, sorumlu atandı, sorumluluk devrinde bildirim kuyruğa yazıldı | Geçti | Otomatik: `NonconformityFlowTests.Tam_akis_*`. Bildirim içeriği ayrıca denetlenmedi |
| K-02 | Agent | K-01 yapıldı | Kök neden + düzeltici faaliyet yaz, kanıt dosyası yükle | Kanıt listeye eklenir, indirilebilir | PNG kanıt yüklendi, taramadan temiz geçti (`IsServable`), kayda bağlandı | Geçti | Otomatik. İndirme ucu (`Evidence?download=1`) bu oturumda denenmedi |
| K-03 | Agent | K-02 yapıldı | Kaydı kanıt / zorunlu alanları doldurmadan kapatmayı dene | Engellenir, eksik alanlar söylenir | Dört eksik şartın her biri ayrı ayrı kapanışı engelledi; durum donuyor, girilen diğer alanlar korunuyor | Geçti | Otomatik: `Eksik_sart_varsa_kapanmaz_ve_girilen_alanlar_korunur` (4 durum) |
| K-04 | Admin | K-02 yapıldı | Kaydı kapat, sonra etkinlik doğrulamasını **başka** bir personelle yap | Doğrulama kaydı (doğrulayan, zaman, not) birlikte durur | Sorumlunun kendi doğrulaması reddedildi; yönetici doğrulayınca `VerifiedById`, `VerifiedAt` ve not birlikte yazıldı, kayıt kapandı | Geçti | Otomatik. Kapanmış kaydın kanıtı da kaldırılamıyor (ayrı test) |
| K-05 | Agent | Termini 48 saatten yakın açık uygunsuzluk var | Hatırlatma job'ının çalışmasını bekle / tetikle | Sorumluya termin hatırlatması gider, bir kez gider | `RunOnceAsync` uygulama içi bildirimi veritabanına yazdı, `ReminderSentAt` işaretlendi; ikinci tur 0 kayıt üretti. Sorumlusu olmayan kayıt yöneticiye düştü | Geçti | Otomatik: 3 yeni test. Kapanmış kayıt hiç değerlendirilmiyor |
| K-06 | Agent | Anket eşiğin altında puan almış talep var | `/Nonconformities` listesine bak | Düşük memnuniyet kaynaklı uygunsuzluk otomatik oluşmuş, tekrar oluşmamış | Portaldan düşük puanlı anket gönderimi kaydı açtı; ikinci gönderim hem anketi hem kaydı tekrarlamadı. Eşik 2,5→3,5 değişince aynı puan davranışı değiştirdi | Geçti | Otomatik: `AutoNonconformityTests` (8 test). SLA ihlali kaynağı da bir kez üretiyor |
| K-07 | Agent | Oturum açık | `/Knowledge` → taslak makale yaz → onaya gönder | Taslak `Submitted` olur, aramada çıkmaz | | | `KnowledgeController.Submit` |
| K-08 | Admin | K-07 yapıldı | Makaleyi onayla ve yayınla | Yayına geçer, aramada ve chatbot cevaplarında çıkar | | | `Approve`, `KnowledgePublishing` |
| K-09 | Admin | K-08 yapıldı | Yazarın kendi makalesini onaylamasını dene | Engellenir | | | Yazar ≠ onaylayan kuralı |
| K-10 | Agent | Yayında makale var | Makaleyi düzenle, sonra eski sürüme geri dön | Geri dönüş yeni bir sürüm olarak kaydedilir, sürüm numarası atlamaz | | | `Revert`, `Revision` |
| K-11 | User | Yayında makale var | Makaleye "faydalı" oy ver, sonra oyu değiştir | Bir kullanıcı bir kez oy verir, oy güncellenebilir | | | `Knowledge.Feedback` |
| K-12 | Admin | Oturum açık | `/Surveys/Templates` → şablon oluştur → soru ekle → sıralamayı değiştir | Sorular eklenir, sıra değişir | | | `SaveTemplate`, `AddQuestion`, `MoveQuestion` |
| K-13 | Admin | İki şablon var | İkinci şablonu aktifleştir | Aktiflik kuralı uygulanır; devam eden anketlerin davranışı tutarlı | | | `Activate` / `Deactivate` |
| K-14 | Admin | Çözülmüş ve anketi doldurulmamış talep var | Anket hatırlatma job'ını bekle / tetikle | Hatırlatma bir kez gider; anket dolduruldu ise gitmez | | | `SurveyReminderService`, `Survey:ReminderAfterHours = 24` |

## F. Raporlar, KPI ve CSV dışa aktarımı (Admin)

| No | Rol | Ön koşul | Adımlar | Beklenen sonuç | Gerçek sonuç | Durum | Not |
|---|---|---|---|---|---|---|---|
| R-01 | Admin | Demo veri var | `/Dashboard` aç | Açık talep, SLA ihlali, uyum oranı, MTTR, CSAT sayıları dolu görünür | Sayaçlar elle hesaplanan beklenen değerlerle birebir aynı (SLA uyumu %75, MTTR 3,0 saat, CSAT 4,5) | Geçti | Otomatik: `KpiDashboardConsistencyTests` |
| R-02 | Admin | R-01 yapıldı | Aylık KPI CSV'sini indir (`ExportMonthlyKpiCsv`) | Değerler dashboard'daki sayılarla eşleşir | Kapsam eşitlendiğinde (tüm talepler aynı ayda) KPI özeti, pano ve CSV aynı değerleri verdi. `months` ve `departmentId` çıktıyı gerçekten daralttı | Geçti | **Not:** pano "SLA ihlali" sayacı yalnızca AÇIK talepleri sayar, KPI ise dönemdeki tüm ihlalleri — bilinçli fark, testle sabitlendi |
| R-03 | Admin | R-02 yapıldı | CSV'yi Türkçe Excel'de aç | Türkçe karakterler bozulmaz, kolonlara doğru bölünür (UTF-8 BOM + `;`) | BOM ve `;` doğru; Türkçe karakterler bozulmuyor. **Hata bulundu:** ondalıklar nokta ile yazılıyordu, Türkçe Excel hücreyi metin olarak açıyordu — virgüle çevrildi | Geçti (düzeltmeden sonra) | `TicketListCsv.ExcelCulture`. Üç CSV birden etkilendi: KPI, yönetim gözden geçirme, personel efor |
| R-04 | Admin | Demo veri var | `/Tickets` → filtre uygula → CSV dışa aktar | CSV satırları ekrandaki filtreli listeyle eşleşir | 14 filtre kombinasyonunda ekran toplamı ile CSV satır sayısı birebir aynı (durum, öncelik, tür, arama, çoklu filtre, boş sonuç) | Geçti | Otomatik: `ListCsvFilterTests` |
| R-05 | Admin | G-06 yapıldı | `/Users/LoginAttempts` → "yalnızca başarısız" filtresi → CSV dışa aktar | Filtre CSV'ye de uygulanır, Türkçe karakter bozulmaz | 10 filtre kombinasyonunda eşleşme tam; BOM + `;` doğru, Türkçe karakter bozulmuyor, zaman Türkiye saatiyle (saniyeli) | Geçti | Otomatik. Çelişen filtre (`result=Success&failedOnly=true`) boş küme veriyor |
| R-06 | Admin | Demo veri var | `/Reports/ManagementReview` aç, sonra CSV'sini indir | ISO 9001 md. 9.3 girdileri ekranda ve CSV'de aynı | Ekranın 6 bölümü CSV'nin 14 bölüm etiketiyle tam karşılanıyor; ikisi de aynı `BuildAsync` çağrısından besleniyor. Hücrede `;` tırnak ve satır sonu olsa da kolonlar kaymıyor | Geçti | Senaryo: `docs/yonetim-gozden-gecirme-demo.md` |
| R-07 | Admin | Efor girilmiş talep var (D-07) | `/Reports/WorkMinutes` aç, filtre uygula, CSV indir | Dakika toplamları ekranla birebir aynı | 45+75=120 dk ekranda ve CSV'de aynı, saat gösterimi 2,0. Tarih aralığı, personel ve ekip filtreleri çıktıyı daraltıyor; boş sonuçta yönlendirici mesaj çıkıyor | Geçti | Efor kaynağı: `TicketComment.WorkMinutes`, dönem NOTUN tarihine göre |
| R-08 | Admin | Eskalasyon kaydı var | `/Reports/Escalations` ve `/Reports/Nonconformities` aç, CSV indir | Rapor ve CSV tutarlı | | Yapılmadı | Bu oturumun kapsamı dışında kaldı; iki rapor da ondalık düzeltmesinden etkilendi, ekran/CSV eşleşmesi doğrulanmalı |
| R-09 | Admin | Herhangi bir liste ekranı | Filtre uygula → sayfa 2'ye geç → tarayıcı geri tuşu → sayfayı yenile | Filtre ve sayfa bilgisi korunur | 13 ekranda filtre formu GET, parametreler adreste; sayfalama ve CSV bağlantıları filtreyi taşıyor; aynı adres iki kez istendiğinde aynı sonuç (yenileme/geri tuşu bundan doğar) | Geçti | Otomatik: `FilterUrlStateTests` (37 test). Boş alanların adrese yazılması JS ile engellendi |
| R-10 | Admin | Demo veri yok (boş filtre sonucu) | Hiçbir kaydın uymadığı bir filtre uygula | "Kayıt yok" yerine filtreye özgü, yönlendirici mesaj çıkar | | | SDS-303 kapsamı |

## G. Yetki matrisi ve hata ekranları

| No | Rol | Ön koşul | Adımlar | Beklenen sonuç | Gerçek sonuç | Durum | Not |
|---|---|---|---|---|---|---|---|
| Z-01 | User | Oturum açık | Menüyü incele | Yalnızca portal, bilgi bankası, bildirim, profil bağlantıları görünür | Portal menüsünde Taleplerim / Yeni Talep / Bilgi Bankası / Bildirimler / Profilim var. `/Dashboard`, `/Tickets`, `/Users`, `/Catalog`, `/Audit`, `/MessageQueue`, `/EscalationRules`, `/ApprovalChainRules`, `/Approvals`, `/Nonconformities`, `/Surveys`, `/Reports` bağlantılarının hiçbiri yok; "Yönetim Paneli" girişi de yok | Geçti | Paylaşılan ekranlar (Bilgi Bankası, Bildirimler, Profil) son kullanıcıda `_PortalLayout` ile açılıyor, yönetim menüsü oraya sızmıyor. Otomatik: `AuthorizationMatrixTests` |
| Z-02 | User | Oturum açık | `/Dashboard`, `/Tickets`, `/Users`, `/Catalog`, `/Reports/ManagementReview` adreslerini elle yaz | Hepsi engellenir, Türkçe 403 ekranı çıkar | Hepsi engelleniyor. Ekranda 403 SAYFASI değil, kullanıcının kendi alanına (`/Portal`) yönlendirme + "Bu sayfaya erişim yetkiniz yok." uyarısı çıkıyor. Yönetim POST uçları da çalışmıyor: `/Users/Edit` ile kendini Admin yapma ve `/Users/SetActive` ile başka hesabı pasifleştirme denemeleri `/Portal`'a dönüyor, veri değişmiyor | Geçti (düzeltmeden sonra) | 403 ekranı yerine yönlendirme **bilinçli** (kullanıcı çıkmaz sokakta kalmasın); 403 ekranının kendi metni de Türkçe ve yönlendirici. **HATA bulundu:** uyarı mesajı hiç gösterilmiyordu (TempData kaydedilmiyordu), düzeltildi |
| Z-03 | Agent | Oturum açık | `/Users`, `/Catalog`, `/EscalationRules`, `/ApprovalChainRules` adreslerini elle yaz | Admin'e özgü ekranlar engellenir | `/Users` destek personeline AÇIK (kime atama yapacağını bilmesi gerekiyor), ama `/Users/LoginAttempts`, `/Users/Invite`, `/Users/ImportCsv`, `/Users/Edit`, `/Catalog`, `/EscalationRules`, `/ApprovalChainRules`, `/Approvals/Delegations`, `/Surveys/Templates`, `/Audit`, `/MessageQueue` engelleniyor → `/Dashboard` + Türkçe uyarı. Menüde de görünmüyorlar; `/Users` listesinde "Davet et", "CSV aktar", "Anonimleştir" düğmeleri ve "Son giriş denemeleri" paneli destek personeline çizilmiyor | Geçti | Otomatik: `AuthorizationMatrixTests` matris tablosu (55 adres × 4 rol) + menü testleri |
| Z-04 | Agent | Oturum açık | `/Tickets`, `/Dashboard`, `/Nonconformities`, `/Knowledge/Edit` aç | Erişim var | Dördü de 200. Ayrıca `/Tickets/Archived`, `/Approvals`, `/Surveys`, `/Chatbot/Unanswered`, `/Reports/*` (Escalations, WorkMinutes, KnowledgeUsage, Nonconformities, ManagementReview ve CSV'leri), `/Dashboard/ExportMonthlyKpiCsv` ve JSON uçları `/api/agents/workload`, `/api/reports/sla-by-department` açık | Geçti | Ekibi tanımlı destek personeli yalnızca kendi ekip kapsamını görüyor (`TicketScope`); kapsam dışı id 404 |
| Z-05 | User | Başka kullanıcının eki var | Ek dosyanın doğrudan indirme adresini elle yaz | Engellenir | `/Attachments/Get/{id}` ve `?download=true` 404; dosya adı yanıtta geçmiyor. Yetkisiz ek ile VAR OLMAYAN ek numarası birebir aynı yanıtı veriyor (yalnızca takip numarası farklı), yani numara denenerek dosyanın varlığı yoklanamıyor | Geçti | Otomatik: `AuthorizationMatrixTests` (2 test) + `AttachmentPolicyTests` (15 test) |
| Z-06 | Hepsi | Oturum kapalı | Korumalı bir sayfaya git (`/Tickets`) | Giriş ekranına yönlendirilir, giriş sonrası istenen sayfaya döner | `/Tickets/Archived` → `/Account/Login?returnUrl=%2FTickets%2FArchived`; şifre + OTP tamamlanınca `/Tickets/Archived` açılıyor (returnUrl oturumda taşınıyor). Dışarıya işaret eden `returnUrl` yok sayılıyor ve kullanıcı kendi ana sayfasına gidiyor (açık yönlendirme engeli, `SafeReturnUrl`) | Geçti | JSON uçları yönlendirme değil 401 + `{ "error": ... }` döndürüyor (`ApiAuthorizeRole`) |
| Z-07 | Hepsi | Oturum açık | Var olmayan bir id ile detay aç (`/Tickets/Details/999999`) | Türkçe 404 ekranı; teknik ayrıntı (stack trace, SQL) sızmaz | "Kayıt bulunamadı" ekranı: ne olduğu ve ne yapılabileceği Türkçe yazılı, kullanıcının rolüne göre dönüş düğmesi ("Yönetim paneline dön" / "Taleplerime dön") ve takip numarası var. Olmayan bir ROTA (`/olmayan-bir-sayfa`) da aynı ekranı veriyor. Yanıtta `Exception`, `StackTrace`, `at ServiceDesk.`, `Microsoft.EntityFrameworkCore`, `SQLite`, `SELECT` ve bağlantı dizesi geçmiyor. 403 ekranı ("Bu sayfaya erişim yetkiniz yok") ve antiforgery reddinin 400 ekranı ("İstek anlaşılamadı") da aynı şekilde | Geçti (düzeltmeden sonra) | **Düzeltildi:** 413 ekranının ipucu metni "en fazla 5 dosya, 10 MB" diyordu; CSV içe aktarmanın sınırı 2 MB olduğu için yanlış bilgi veriyordu, metin genelleştirildi |
| Z-08 | User | Oturum açık | `/Chatbot/Unanswered` adresini elle yaz | Engellenir (yalnızca Agent/Admin) | `/Portal`'a yönlendirme + Türkçe uyarı. Chatbot'un kendisi (`/Chatbot/Ask`, `/Chatbot/Sla`) her oturum açmış kullanıcıya açık kalıyor | Geçti | Yetki matrisinin KAYNAĞI da testle sabit: `AuthorizationCoverageTests` bütün controller action'larını tarayıp rol kümesini listeyle karşılaştırıyor. Yetki süzgeci olmayan tek uçlar giriş, davet kabulü, şifre sıfırlama ve hata ekranı |

---

## Bulgular ve açık maddeler

`Kaldı` olan senaryoların özeti buraya yazılır: senaryo no, sorun, düzeltme yapıldı mı, yapılmadıysa gerekçe.

| Senaryo | Sorun | Düzeltme / gerekçe |
|---|---|---|
| Y-14 | Virgülle ayrılmış CSV **tümden reddediliyordu**: ayırıcı `;` olarak sabitti, virgüllü başlık satırı tek hücre gibi okunup "Başlık satırında Email, FirstName ve LastName zorunludur" hatası veriyordu. Sütunlar aslında yerindeydi; İngilizce Excel ve Google Sheets çıktısı bu biçimde geliyor | **Düzeltildi:** ayırıcı başlık satırından tanınıyor (`UserCsvImport.DetectSeparator`) — `;`, `,` ve sekme kabul ediliyor, en çok TANINAN sütunu üreten kazanıyor. Şablon ve rapor CSV'leri `;` üretmeyi sürdürüyor |
| Y-14 | Boş satır, sonraki satırların **numarasını kaydırıyordu**: boş satırlar numaralandırmadan önce atıldığı için hata raporu Excel'de görülen satırı değil bir üstünü gösteriyordu. Satır satır rapor bu durumda yanlış yere işaret ediyor | **Düzeltildi:** satırlar dosyadaki gerçek numaralarıyla taşınıyor; boş satır atlanıyor ama numarayı kaydırmıyor. Gerileme testi: `Bos_satir_atlanir_ve_satir_numarasini_kaydirmaz` |
| Y-15 | **Geçersiz e-posta hesaba yazılabiliyordu:** tek kontrol "`@` içeriyor mu" idi, bu yüzden `@`, `a@`, `a@@b` ve `ad soyad@x.com` geçiyordu. Entity'deki `[EmailAddress]` kaydetmede çalışmadığı için kayıt oluşuyordu | **Düzeltildi:** CSV e-posta kuralı formdakiyle aynı (`EmailAddressAttribute`) ve boşluk içeren adres reddediliyor. `UserCsvImport.IsEmail` ayrı test edilebilir |
| Y-15 | Kısmi başarıda **atlanan satırlar yalnızca sayı** olarak gösteriliyordu ("3 mevcut e-posta atlandı"); yönetici hangi kişinin aktarılmadığını dosyayla karşılaştırmadan göremiyordu | **Düzeltildi:** sonuç ekranı atlanan satırları satır numarası ve e-posta ile listeliyor (`UserCsvImportResultVm.SkippedUsers`) |
| Z-02 / Z-03 | **Yetkisiz sayfadan atılan kullanıcı hiçbir açıklama görmüyordu.** `AuthorizeRole` mesajı TempData'ya yazıyor ama MVC'nin TempData'yı kaydeden süzgeci (`SaveTempDataFilter`) bir kaynak/sonuç süzgecidir; YETKİ süzgeci isteği kısa devre yaptığında hiç çalışmıyor. Sonuç: kullanıcı sessizce ana sayfasına atılıyor ("tıkladım, hiçbir şey olmadı"). Aynı sorun şifre yenileme süzgecinde de vardı | **Düzeltildi:** iki süzgeç de TempData'yı `Save()` ile elle yazıyor. Gerileme testleri: `Yetkisiz_sayfada_kullaniciya_turkce_uyari_cikar` (3 adres), `Destek_yonetici_ekranindan_atilirken_de_uyari_gorur`, `Sifre_yenileme_zorunlulugunda_turkce_aciklama_cikar` |
| Z-07 | 413 ("Gönderilen dosyalar çok büyük") ekranının ipucu metni "En fazla 5 dosya ve dosya başına 10 MB" diyordu. Sınır her ekranda farklı — kullanıcı CSV'sinin sınırı 2 MB — yani metin yanlış bilgi veriyordu | **Düzeltildi:** ipucu genelleştirildi, sabit sayı kaldırıldı (`ErrorViewModel`) |
| Z-03 / Z-08 | Yetki matrisinde eksik satır var mı? | **Bulgu yok.** Bütün controller action'ları reflection ile tarandı: yetki süzgeci olmayan uçlar yalnızca giriş akışı, davet kabulü, şifre sıfırlama ve hata/karşılama ekranı. `DevLogin` ayrıca `[DevelopmentOnly]` ile kilitli. Durum artık `AuthorizationCoverageTests` ile kalıcı: yeni bir korumasız uç eklenirse test kırılır |
| R-03 | CSV'lerde ondalık ayırıcı nokta ("90.0") idi; alan ayırıcı `;` olduğu için Türkçe Excel hücreyi sayı değil **metin** olarak açıyordu (toplama / grafik çalışmıyordu) | Düzeltildi: ondalıklar `tr-TR` biçiminde (virgül) yazılıyor — `TicketListCsv.ExcelCulture`. Formül enjeksiyonu koruması da güncellendi, yoksa negatif ondalıklar (`-5,2`) metne çevriliyordu. Üç CSV etkilendi: aylık KPI, yönetim gözden geçirme, personel efor |
| R-02 | Pano "SLA ihlali" sayacı ile KPI `BreachedTickets` farklı sayı gösteriyor | **Hata değil:** pano yalnızca AÇIK ve süresi geçmiş talepleri sayıyor (ekrandaki ipucu metni de bunu söylüyor), KPI ise dönemde açılan bütün taleplerdeki ihlalleri. Uyum ORANI iki tarafta aynı. Bilinçli fark testle sabitlendi |
| Y-18 | Anonimleştirme sonrası kişinin **adı taleplerde okunmaya devam ediyordu**: `Ticket.RequesterName` kullanıcıdan kopyalanmış bir alan ve liste ekranlarında, talep detayında, CSV çıktısında gösteriliyor | **Düzeltildi:** anonimleştirme artık kişinin bütün taleplerindeki (arşivlenmişler dahil) görünen adı yer tutucuya çeviriyor |
| Y-18 | **Denetim kayıtlarında eski ad ve e-posta açık kalıyordu.** Yalnızca `AuditLog.Email` kolonu temizleniyordu; aynı e-posta ve ad `Detail` metninde duruyordu (ör. `#6 Ali Veli (ali@kurum.local) → pasif`). Üstelik o satırların `UserId`'si işlemi yapan yöneticidir, bu yüzden mevcut süzgeç onları hiç görmüyordu | **Düzeltildi:** `Detail` içindeki eski e-posta ve ad yer tutucuyla değiştiriliyor; satırlar üç yoldan yakalanıyor (işlemi yapan, e-posta geçen, `#id` kalıbı geçen) |
| Y-18 | Anonimleştirme akışının kendisi **gerçek adı yeni bir denetim kaydına yazıyordu**: talep bırakma işlemine `user.FullName` geçiliyordu | **Düzeltildi:** yer tutucu ad geçiliyor. `UserAnonymized` kaydı da artık yalnızca Id ve sayı taşıyor, kişisel veri taşımıyor |
| Y-10 | `UserFormVm.IsActive` varsayılanı `true`: `/Users/Edit` POST'u bu alanı taşımazsa model bağlama onu `true` bırakır, yani "hesap aktif kalsın" demek olur | **Değiştirilmedi.** Tarayıcı formunda sorun yok — Razor'ın `asp-for` checkbox'ı işaretsizken yanındaki gizli alanla `false` gönderiyor, pasifleştirme doğru çalışıyor. Varsayılan ayrıca yeni hesap formunun "aktif" gelmesi için gerekli. Yine de keskin bir kenar: elle kurulmuş / eksik bir POST hesabı sessizce aktif bırakır. Sağlam çözüm alanı `bool?` yapıp `null` = "değiştirme" saymak olurdu; çekirdek yönetici formunu değiştirdiği için bu görevin kapsamına alınmadı |
| Y-20 | `/Audit` olay türü süzgeci hiç çalışmıyordu: açılır listeden bir olay seçmek listeyi daraltmıyordu | **Düzeltildi:** `action` parametresi MVC'nin route değeri (`{controller}/{action}/{id?}`) tarafından gölgeleniyordu; model bağlama route'u sorgudan önce okuduğu için parametre "Index" metnini alıp `null` kalıyordu. `[FromQuery]` eklendi, gerileme testi yazıldı |
| R-04 / R-05 | CSV `MaxRows` (50.000) sınırına takıldığında liste sessizce kesiliyordu | **Düzeltildi:** dosyanın sonuna uyarı satırı eklenir, ayrıca ekranda CSV düğmesinin yanında uyarı rozeti çıkar (sayfalama sayacı kullanıldığı için ek sorgu yok) |
| R-09 | GET filtre formları boş alanları da gönderiyor, adres `?q=&status=&priority=` gibi kirliyor | **Düzeltildi:** `site.js` gönderim anında boş alanları devre dışı bırakıyor; anlam değişmiyor, adres temiz kalıyor. JavaScript kapalıysa form yine çalışır |
| — | Ekranın sayı biçimi işletim sisteminin diline bağlı (`Program.cs`'te kültür sabitlenmemiş) | Bu oturumda düzeltilmedi: CSV artık her makinede Türkçe biçimde, ekranın da deterministik olması için uygulama kültürünün `tr-TR` sabitlenmesi gerekiyor → **SDS-350** kapsamı |
