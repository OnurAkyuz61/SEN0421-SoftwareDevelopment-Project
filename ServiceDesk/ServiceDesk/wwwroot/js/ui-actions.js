// ServiceDesk — onay pencereleri ve küçük sayfa eylemleri
//
// Neden ayrı dosya?
// Eskiden düğmelerde onclick="return confirm('...')" yazıyordu. Bu iki
// sorun çıkarıyordu:
//   1) GÜVENLİK: metnin içinde kullanıcıdan gelen bir değer varsa (ör. ek
//      dosyanın adı) tek tırnak ile JavaScript'e "kaçılabiliyordu":
//      a');alert(1);('.png adlı dosyayı silmeye çalışan personelin
//      tarayıcısında saldırganın kodu çalışırdı (depolanmış XSS).
//   2) CSP: Content-Security-Policy satır içi olay özniteliklerini engeller.
//
// Artık HTML'de yalnızca veri var:
//   <form data-confirm="Silinsin mi?">           → gönderilmeden önce sorar
//   <button data-confirm="Kapatılsın mı?">        → tıklanınca sorar
//   <button data-sd-action="print">               → yazdır
//   <button data-sd-action="back">                → önceki sayfa
// Metin confirm()'e DÜZ METİN olarak verilir; HTML/JS olarak yorumlanmaz.
//
// Dinleyiciler document üzerinde: portal popup'ına sonradan yüklenen
// içerikte de çalışır. "capture" aşamasında çalışır ki onay verilmezse
// başka hiçbir gönderim / yükleniyor davranışı tetiklenmesin.
(function () {
    'use strict';

    function sor(el) {
        var metin = el.getAttribute('data-confirm');
        return !metin || window.confirm(metin);
    }

    document.addEventListener('click', function (e) {
        var hedef = e.target instanceof Element ? e.target : null;
        if (!hedef) { return; }

        var onay = hedef.closest('[data-confirm]:not(form)');
        if (onay && !sor(onay)) {
            e.preventDefault();
            e.stopImmediatePropagation();
            return;
        }

        var eylem = hedef.closest('[data-sd-action]');
        if (!eylem) { return; }
        switch (eylem.getAttribute('data-sd-action')) {
            case 'print':
                e.preventDefault();
                window.print();
                break;
            case 'back':
                e.preventDefault();
                window.history.back();
                break;
        }
    }, true);

    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-confirm')) { return; }
        if (!sor(form)) {
            e.preventDefault();
            e.stopImmediatePropagation();
        }
    }, true);
})();
