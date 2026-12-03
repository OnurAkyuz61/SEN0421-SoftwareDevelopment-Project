# Smoke tests — traceability table


For each smoke check in this week's task list: **what** is verified, **with which test**, and the steps if you want to try it manually.

- **Automated**: runs every time `qa-kontrol.bat` (or `dotnet test`) runs. Newly written tests are in **bold**.
- **Manual**: things that need to be seen once in the browser before the presentation.

> **Status note:** the new tests were written in this environment but could not be built and run here because there was no .NET/NuGet access. The first job is to run `qa-kontrol.bat` and check the result file. If a test breaks, it is written to the bug list with the source "QA test".

## 1. Sign-in

| Check | Expected | Automated test |
|---|---|---|
| Wrong password lockout | After 5 wrong attempts in 15 minutes, even the **correct** password is not accepted. The lock is tied to the email address and does not affect other accounts. `LockedOut` is written to the audit trail | **`GirisVeOturumSmokeTests.Bes_hatali_sifreden_sonra_dogru_sifre_de_kabul_edilmez`**, **`Kilit_diger_hesaplari_etkilemez`** |
| OTP resend limit (4) | 4 codes are sent, on the 5th request the code is **not** sent, the pending sign-in is cancelled ("Too many codes requested"), `OtpSendLimitExceeded` is written to the audit trail | **`OtpGonderimSiniriTests.Bir_giriste_en_fazla_dort_kod_gonderilir_besincide_giris_iptal_olur`**, **`Son_gonderilen_kod_ile_giris_tamamlanir`** |
| Resend wait time (30 s) | No new code is generated before the time is up | `KalanUatSenaryolariTests.G04_…` |
| Wrong code limit (5) | After 5 wrong attempts the code becomes invalid | `KalanUatSenaryolariTests.G03_…` |
| Code lifetime (5 min) | An expired code is rejected | `KalanUatSenaryolariTests.G05_…` |
| Session timeout warning | For a session idle for 30 min, a warning dialog 2 min before | `KalanUatSenaryolariTests.G09_…` · **Manual:** write `"Auth": {"IdleTimeoutMinutes": 3}` in `appsettings.Development.json` and wait 1 min |
| 8-hour absolute time | Even with activity, the session closes 8 hours after sign-in and the sign-in screen states the reason | **`MutlakOturumSuresiTests.Mutlak_sure_dolunca_islem_yapilsa_bile_oturum_kapanir`** (with the time set to 0). That the value is 8: **`Oturum_ve_OTP_ayarlari_teslim_edilen_degerlerdedir`** |
| Return address | After sign-in, return to the requested page, only within the site | `LoginOtpFlowTests.Giris_sonrasi_donus_adresine_gidilir`, **`GuvenlikTaramasiTests.Giris_returnUrl_ile_baska_siteye_gonderilmez`** |

## 2. Account password policy

| Check | Expected | Automated test |
|---|---|---|
| Complexity | At least 8 characters, upper + lower case letters, a digit and a special character | `PasswordRulesTests`, **`SifrePolitikasiSmokeTests.Zayif_sifre_profilden_kaydedilemez`** (5 violation types), **`Guclu_sifre_kaydedilir_ve_yeni_sifreyle_giris_yapilir`** |
| Last 5 passwords | The last 5 passwords cannot be reused | `KalanUatSenaryolariTests.G10_…` (reset path), **`Mevcut_sifre_profilden_yeniden_konamaz`** (profile path) |
| 90 days | With a password older than 90 days, every page except the profile redirects to `/Profile`; the lock lifts once it is changed | `PasswordRulesTests` (day calculation), **`Doksan_gunu_gecen_sifre_yenilenmeden_baska_sayfa_acilmaz`**, **`Doksan_gunu_gecmeyen_sifre_engellenmez`** |
| Change at first sign-in | An account with `MustChangePassword` cannot enter the panel without changing its password | **`Ilk_giriste_sifre_degistirilmeden_panel_acilmaz`** |
| Reset link lifetime | The link is valid for 1 hour; when expired, an "invalid or expired" message appears | `PasswordRulesTests` (cleanup), **`Suresi_dolan_sifirlama_baglantisi_kabul_edilmez`** · single use: `G08_…` |

## 3. Session

| Check | Expected | Automated test |
|---|---|---|
| Concurrent session (MaxConcurrentSessions = 1) | On the second sign-in, the first browser drops to the sign-in screen with `?reason=concurrent` on its next request; a single session remains in the DB | **`GirisVeOturumSmokeTests.Ikinci_giris_ilk_oturumu_dusurur`** |
| Administrator forced sign-out (ForceLogout) | All sessions of the target are closed, the account is not deactivated (can sign in again), an audit record is written. Agents cannot do this | **`Yonetici_zorla_cikis_yapinca_kullanici_bir_sonraki_istekte_duser`**, **`Destek_personeli_zorla_cikis_yapamaz`** |

## 4. Notification queue

| Check | Expected | Automated test |
|---|---|---|
| MessageQueueWorker | Email / SMS is sent in the worker, not within the request | `BackgroundJobTimingTests` (timing), **`BildirimSmokeTests.Kapatilan_kanal_icin_…`** (the dispatcher really sends) |
| Retrying a failed send | After the 1st error, again after ~60 s; not retried before its time; "failed" at the 5th error | `NewFeatureTests.Yeniden_deneme_ustel_…`, **`MesajKuyruguSmokeTests.Basarisiz_gonderim_yeniden_denenir_sinirda_basarisiz_olur_yonetici_yeniden_kuyruga_alir`** |
| Admin queue screen | A failed record appears in `/MessageQueue?state=failed`, is sent after "Retry"; agents cannot open the screen | same test + **`Destek_personeli_kuyruk_ekranini_acamaz`** |

## 5. Approval flow

| Check | Expected | Automated test |
|---|---|---|
| High-risk change chain | Multi-step approval; the same person cannot complete the chain alone; an agent cannot give final approval | `ApprovalPolicyTests` (11 rules), `NewFeatureTests.Zincir_kurali_…`, `KalanUatSenaryolariTests.D15_…` (end to end) |
| CAB record | At high risk, final approval requires a CAB record | `NewFeatureTests.Yuksek_risk_nihai_onay_CAB_kaydi_ister` |
| Delegation | The delegate gives final approval on behalf of the delegator; cannot without a delegation; not counted twice in the same round | `NewFeatureTests.Vekil_…` (3 tests) |
| Reminder | Every 24 hours, at the threshold | `NewFeatureTests.Onay_hatirlatma_zamani`, `BackgroundJobTimingTests.Onay_hatirlatmasi_…` (4 tests) |
| Fixing and resubmitting a rejected one | Up to the limit (3); approvals from the previous round don't count | `NewFeatureTests.Reddedilen_talep_sinira_kadar_…`, `Onceki_turun_onaylari_…` |
| Approval outside the implementation window | If the window has passed, approval is blocked (rejection is free) | `NewFeatureTests.Pencere_gectiyse_onay_engellenir_red_serbest`, `Pencere_zorunluysa_…` |

**Manual (presentation rehearsal):** open a "Change" request as a user → as an agent set risk = High and enter a plan window → agent gives the 1st approval → administrator tries to approve without filling in the CAB fields (must be blocked) → fill in CAB, approve → reject with a reason using a second administrator account → the user fixes and resubmits.

## 6. Escalation

| Check | Expected | Automated test |
|---|---|---|
| Automatic escalation with SlaMonitorService | A request whose SLA ran out 3 hours ago: the breach is flagged, level 1 (0 min) and level 2 (120 min) are applied, the priority goes up, SLA breach + escalation notifications are sent, not applied again in the second round | `BackgroundJobTimingTests` (thresholds), `NewFeatureTests.Eskalasyon_…`, **`EskalasyonSmokeTests.Sla_asilan_talep_otomatik_eskale_edilir_ve_bildirim_gider`**, **`Suresi_dolmamis_talep_eskale_edilmez`** |
| Manual escalation | Reason 5–250 characters; record "manual"; audit trail | **`Manuel_eskalasyon_gerekce_ister_ve_manuel_kayit_olusturur`**, **`Cozulmus_talep_manuel_eskale_edilemez`** |
| Escalation rules | The screen is open only to the administrator | **`Eskalasyon_kurallari_ekrani_yalnizca_yoneticiye_acilir`** |
| Escalation report | Listed on screen and in the CSV | **`Sla_asilan_talep_…`** (report + CSV), `KalanUatSenaryolariTests.R08_…` |

## 7. Service catalog

| Check | Expected | Automated test |
|---|---|---|
| `applyServiceItem` autofill | The option carries category / priority / type data | **`KatalogSmokeTests.Hizmet_secimi_icin_otomatik_doldurma_verisi_formda_bulunur`** · **Manual:** Portal → New request → select a service → category and priority must change |
| Same rule on the server side | Category / priority / team come from the service even with JavaScript off | `PortalSmokeTests.P03c_…`, **`Hizmet_secilince_kategori_oncelik_ve_ekip_sunucuda_doldurulur`** |
| Inactive item | The server rejects: `Service "X" is no longer used (inactive). Select another…` | **`Pasif_hizmet_kalemi_ile_talep_acilmaz_ve_nedeni_soylenir`** (**fixed:** previously "Select a valid service.") |
| Deleted item | `The service you selected was not found; it may have been removed…` | **`Olmayan_hizmet_kalemi_…`** |

## 8. Notification preferences and digest

| Check | Expected | Automated test |
|---|---|---|
| Preferences are saved | Profile → in-app / email / SMS per type + daily digest | **`BildirimSmokeTests.Kapatilan_kanal_icin_bildirim_uretilmez_acilan_kanal_gonderilir`**, **`Eposta_kapatilinca_eposta_kuyruga_girmez`** |
| Dispatcher follows the preference | No record is produced for a disabled channel, an enabled channel is sent | same tests |
| Critical notification cannot be turned off | SLA breach / escalation / approval pending: even if the form is tampered with and "off" is sent, the in-app record is written; the box is locked on screen | **`Kritik_bildirim_tercihle_kapatilamaz_form_kurcalansa_bile`** (3 types), **`Profil_ekraninda_kritik_turlerin_kutusu_kilitli_gorunur`** · Result: **cannot be turned off ✅**, no fix needed. The email channel is a personal preference by design, see the security review |
| Daily digest (DailyDigestService) | Once a day to a user who has it on, never to one who has it off; the content lists open requests | `BackgroundJobTimingTests.Gunluk_ozet_…`, **`Gunluk_ozet_acik_kullaniciya_gunde_bir_kez_kapali_kullaniciya_hic_gitmez`** |
| UnreadCountCache | After a new notification and "read", the counter updates without waiting 60 s | **`Okunmamis_sayaci_yeni_bildirimde_ve_okununca_hemen_guncellenir`** |

## 9. Go-live readiness

| Check | Automated test |
|---|---|
| DevLogin off in Production (404 with / without a token) | **`CanliOrtamTests.DevLogin_…`** (2 tests, 5 cases) |
| DevDataSeeder does not run in Production | **`CanliOrtamTests.Ornek_veri_uretilmedi`** |
| No demo OTP code on screen in Production | **`Kod_ekraninda_demo_kod_gosterilmez`** |
| Session cookie Secure / HttpOnly / SameSite | **`Oturum_cerezi_guvenli_ve_HttpOnly`** |
| The application does not start with missing configuration | **`QaBirimTests.Baglanti_dizesi_yoksa_…`**, **`LocalDB_canli_ortamda_hata_sayilir`** |
| /health | **`HealthUcuTests`**, **`CanliOrtamTests.Health_…`** |
| Error page tracking no. ↔ log file | **`HataIzlemeKoduTests`** |
| Final demo data pinned | **`DemoVeriSabitlemeTests`** (accounts, passwords, 18 requests, scenario variety, no duplication on the second run) |
| Migration chain on an empty DB + model diff | `qa-kontrol.bat` step 6 |
