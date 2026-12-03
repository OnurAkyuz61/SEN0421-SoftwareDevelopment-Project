# Tarayıcı testi — tüm site taraması

Chrome, Firefox, WebKit (Safari motoru) ve Edge'de; Kullanıcı / Destek / Yönetici rolleri ve giriş yapmamış ziyaretçi için sitedeki bütün bağlantıları gezer. 404 / 500, kırık bağlantı, yüklenemeyen dosya, JavaScript konsol hatası, CSP ihlali ve yetki açığı bulur, her sayfanın ekran görüntüsünü alır.

```bat
pip install -r requirements.txt
python -m playwright install chromium firefox webkit

rem Uygulama ayrı pencerede çalışıyor olmalı (Development):  cd ServiceDesk\ServiceDesk  &&  dotnet run
python tarayici_testi.py
```

Sonuç: `sonuc/rapor.html` (göz at), `sonuc/hatalar.csv` (hata listesine yapıştır), `sonuc/ekran/*.png`.

Seçenekler için `python tarayici_testi.py --help`. Ayrıntı: [docs/qa/tarayici-uyumlulugu.md](../../docs/qa/tarayici-uyumlulugu.md)

Script yalnızca GET ile gezinir, form göndermez; yine de demo veritabanında çalıştırın.
