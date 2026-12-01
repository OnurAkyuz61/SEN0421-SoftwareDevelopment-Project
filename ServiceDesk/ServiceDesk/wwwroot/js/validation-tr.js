// İSTEMCİ TARAFI DOĞRULAMANIN TÜRKÇE SAYI / TARİH BİÇİMİNE UYUMU (SDS-302)
//
// Sorun: uygulama kültürü tr-TR (Program.cs). Sunucu "3,5" değerini geçerli
// bir ondalık sayı olarak okur. jQuery Validation'ın kendi "number" kuralı
// ise İngilizce biçime göre yazılmıştır ("3.5" kabul, "3,5" RET) ve "date"
// kuralı tarihi new Date() ile okur ("01.12.2026" RET). Sonuç: tarayıcı
// formu reddeder, sunucu kabul ederdi — aynı veri için iki farklı karar.
//
// Burada yalnızca İSTEMCİ kuralları sunucunun kültürüne çekiliyor; sunucu
// tarafındaki doğrulama ve metinler değişmiyor, dolayısıyla kullanıcı iki
// tarafta da AYNI mesajı görür.
//
// Not: bugünkü formlarda ondalık alan yok (bütün sayı girişleri tam sayı:
// sıra no, dakika, seviye, yüzde). Kural yine de buraya yazıldı, çünkü
// ondalık bir alan eklendiği gün hata sessizce ve yalnızca tarayıcıda
// ortaya çıkardı.
(function () {
    'use strict';

    if (!window.jQuery || !jQuery.validator) { return; }

    var $ = jQuery;

    // "1.234,5" / "3,5" / "-3,5" / "1234" kabul; binlik ayırıcı nokta,
    // ondalık ayırıcı virgül (tr-TR)
    var TR_SAYI = /^-?(?:\d+|\d{1,3}(?:\.\d{3})+)(?:,\d+)?$/;

    // gg.aa.yyyy — tarayıcının <input type="date"> alanı ISO gönderdiği için
    // bu kural yalnızca elle yazılan metin alanlarında devreye girer
    var TR_TARIH = /^(\d{2})\.(\d{2})\.(\d{4})$/;

    $.validator.methods.number = function (value, element) {
        return this.optional(element) || TR_SAYI.test(value);
    };

    $.validator.methods.date = function (value, element) {
        if (this.optional(element)) { return true; }

        // ISO (tarayıcının date alanı) olduğu gibi geçerli
        if (/^\d{4}-\d{2}-\d{2}/.test(value)) { return !isNaN(Date.parse(value)); }

        var m = TR_TARIH.exec(value);
        if (!m) { return false; }

        var gun = +m[1], ay = +m[2], yil = +m[3];
        var d = new Date(yil, ay - 1, gun);
        // 31.02.2026 gibi var olmayan günler elenir
        return d.getFullYear() === yil && d.getMonth() === ay - 1 && d.getDate() === gun;
    };

    // Aralık (range) kuralı da sayıyı kendi okur: virgüllü değeri noktaya
    // çevirip karşılaştırır
    var araliginAslı = $.validator.methods.range;
    $.validator.methods.range = function (value, element, param) {
        if (this.optional(element)) { return true; }
        var sayi = String(value).replace(/\./g, '').replace(',', '.');
        return araliginAslı.call(this, sayi, element, param);
    };
})();
