# Retrospektif ve lessons learned

**Proje:** ServiceDesk (SDS-07) · **Sprintler:** 1–4  
**Biçim:** Ne iyi gitti · Ne zorlandı · Öğrendiklerimiz · İleriye dönük öneriler

---

## Ne iyi gitti

- **Erken çalışan dikey dilim:** Portal → atama → SLA ile hızlı demo; sonraki sprintler üzerine eklendi.
- **Test alışkanlığı:** WebApplicationFactory entegrasyon testleri UAT satırlarını otomatikleştirdi; 96 senaryonun kapanması hızlandı.
- **ISO’yu ekrana bağlamak:** md. 9.3 ManagementReview ve NC akışı “standart maddesi”ni somutlaştırdı.
- **Yapılandırılabilir stub’lar:** Messaging / Scanner / Chatbot provider modeli gerçek entegrasyona kapı bıraktı, ders kapsamını aşmadan.
- **Cross-platform kurulum:** Docker SQL Server + `/health` Mac/Windows farkını yönetilebilir kıldı.

## Ne zorlandı

- **Simülasyon vs gerçek beklenti:** SMS/OTP’nin “çalışıyor gibi” anlatılması sunumda net sınır cümlesi gerektiriyor.
- **Seed ve demo tutarlılığı:** KPI/rapor doluluğu için sabit seed ve zaman aralığı şart; aksi halde boş ekran riski.
- **Güvenlik ayrıntıları:** CSP + satır içi script yasağı geç keşfedilen XSS’i pahalıya patlatabilirdi; QA haftası kritik oldu.
- **Kapsam kayması:** Chatbot / Retention / KVKK değerli ama zaman baskısında önceliklendirme gerekti.
- **Dokümantasyon gecikmesi:** Kod önde gitti; final haftada belge yoğunluğu arttı.

## Lessons learned

1. Kabul senaryosunu yazarken **uç noktayı Not kolonuna** yazmak otomatik teste çevirmeyi kolaylaştırır.  
2. Soft-delete varsa **elden çıkarma politikası** (Retention) aynı sprintte tasarlanmalı; aksi halde disk ve KVKK riski birikir.  
3. “Yalnızca rapor” OrphanScan varsayılanı doğru: yanlış pozitif üretim dosyası siler.  
4. Rol matrisi testi (`AuthorizationMatrixTests`) menü çoğaldıkça regresyonu yakalar.  
5. Performans iddiası için **ölçüm + indeks kararı** belgesi (`performans-raporu.md`) sunumda savunulabilir.

## İleriye dönük (ders sonrası / ürünleşme)

| Öncelik | Öneri |
|---|---|
| Yüksek | Kurumsal kimlik (SSO/AD) |
| Yüksek | Gerçek SMS + SMTP operasyon runbook |
| Orta | ClamAV / Defender scanner adaptörü |
| Orta | CMDB veya envanter entegrasyonu |
| Düşük | Full-text KB arama; chatbot kota’nın kalıcı store’u |

## Takım notu

Roller (analiz, geliştirme, QA, sunum) Sheets Task Manager’da izlendi. Son sprintte QA + UAT kapanışı ile “özellik bitmiş sayılmaz, kanıt bitmiş sayılır” kuralı oturdu.

**Genel değerlendirme:** Süreç odaklı teslim başarılı; bilinçli kısıtlar şeffaf bırakıldı.
