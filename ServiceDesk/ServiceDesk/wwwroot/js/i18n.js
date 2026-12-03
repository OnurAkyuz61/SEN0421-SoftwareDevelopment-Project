// ==========================================================================
// ServiceDesk — arayüz dili (TR / EN)
// --------------------------------------------------------------------------
// Uygulamanın asıl dili Türkçedir; sunucu her ekranı Türkçe üretir. Kullanıcı
// üst bardaki dil düğmesiyle İngilizceyi seçerse bu betik sayfadaki metinleri
// wwwroot/i18n/en.json sözlüğüyle tarayıcıda çevirir.
//
//   • Seçim localStorage["sd-lang"] = "tr" | "en" olarak saklanır.
//   • Sözlük iki bölümdür: "exact" (birebir metin) ve "patterns" ({0}, {1}
//     yer tutuculu kalıplar; ör. "Toplam {0} talep" → "{0} requests in total").
//   • Metin düğümleri ve placeholder / title / aria-label / data-confirm /
//     data-val-* öznitelikleri çevrilir. Kullanıcının yazdığı değerler
//     (input value, textarea, pre/code) ÇEVRİLMEZ: form verisi değişmez.
//   • Sonradan eklenen içerik (sohbet asistanı, doğrulama mesajları, modal
//     içerikleri) MutationObserver ile aynı sözlükle çevrilir.
//   • window.confirm / window.alert metinleri de sözlükten geçer.
//
// Sözlükte karşılığı olmayan metin olduğu gibi (Türkçe) kalır; bu nedenle
// kullanıcıların girdiği veriler (talep başlıkları, yorumlar) değişmez.
// ==========================================================================
(function () {
    'use strict';

    var KEY = 'sd-lang';
    var root = document.documentElement;

    function currentLang() {
        try { return localStorage.getItem(KEY) === 'en' ? 'en' : 'tr'; } catch (e) { return 'tr'; }
    }

    function setLang(lang) {
        try { localStorage.setItem(KEY, lang); } catch (e) { /* depolama kapalı */ }
        document.cookie = KEY + '=' + lang + ';path=/;max-age=31536000;samesite=lax';
        location.reload();
    }

    var lang = currentLang();
    // Sunucu tarafı (CSV başlıkları) dili çerezden okur: seçim yerelde
    // varsa çerez de aynı değeri taşısın
    if (document.cookie.indexOf(KEY + '=' + lang) < 0) {
        document.cookie = KEY + '=' + lang + ';path=/;max-age=31536000;samesite=lax';
    }
    var exact = {};
    var patterns = [];

    // ───── Dil düğmesi ─────────────────────────────────────────────────────
    function wireToggles() {
        var btns = document.querySelectorAll('[data-lang-toggle]');
        for (var i = 0; i < btns.length; i++) {
            var b = btns[i];
            if (b.__sdWired) { continue; }
            b.__sdWired = true;
            var other = lang === 'en' ? 'tr' : 'en';
            var label = b.querySelector('[data-lang-label]');
            if (label) { label.textContent = other.toUpperCase(); }
            b.setAttribute('data-no-i18n', '');
            b.setAttribute('aria-label', lang === 'en' ? 'Türkçe arayüze geç' : 'Switch to English');
            b.setAttribute('title', lang === 'en' ? 'Türkçe' : 'English');
            b.setAttribute('lang', other);
            b.addEventListener('click', function () { setLang(lang === 'en' ? 'tr' : 'en'); });
        }
    }

    function done() {
        root.classList.remove('sd-i18n-pending');
    }

    window.sdT = function (s) { return s; };

    if (lang !== 'en') {
        done();
        if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', wireToggles);
        } else { wireToggles(); }
        return;
    }

    // ───── Çeviri ──────────────────────────────────────────────────────────
    var MONTHS = {
        'Ocak': 'January', 'Şubat': 'February', 'Mart': 'March', 'Nisan': 'April',
        'Mayıs': 'May', 'Haziran': 'June', 'Temmuz': 'July', 'Ağustos': 'August',
        'Eylül': 'September', 'Ekim': 'October', 'Kasım': 'November', 'Aralık': 'December',
        'Pazartesi': 'Monday', 'Salı': 'Tuesday', 'Çarşamba': 'Wednesday', 'Perşembe': 'Thursday',
        'Cuma': 'Friday', 'Cumartesi': 'Saturday', 'Pazar': 'Sunday',
        'sa': 'h', 'dk': 'min', 'sn': 's', 'gün': 'days', 'saat': 'hours'
    };
    var MONTH_RE = new RegExp('^[\\d\\s.,:/%\\-–()·]*(?:(?:' + Object.keys(MONTHS).join('|') +
        ')(?![\\wçğıöşü])[\\d\\s.,:/%\\-–()·]*)+$');
    var LETTERS = /[A-Za-zÇĞİÖŞÜçğıöşü]/;

    function escapeRe(s) { return s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'); }

    function compile(list) {
        var out = [];
        for (var i = 0; i < list.length; i++) {
            var tr = list[i][0], en = list[i][1];
            // "~" ile başlayan kalıpta yer tutucu serbest metin olabilir
            // (ör. "~{0} düzenle" → şablon / politika adı)
            var loose = tr.charAt(0) === '~';
            if (loose) { tr = tr.slice(1); }
            var order = [];
            var lit = tr.replace(/\{(\d+)\}/g, '');
            var src = '^' + tr.split(/(\{\d+\})/).map(function (part) {
                var m = /^\{(\d+)\}$/.exec(part);
                if (m) { order.push(+m[1]); return '(.+?)'; }
                return escapeRe(part);
            }).join('') + '$';
            out.push({ re: new RegExp(src), order: order, en: en, loose: loose, short: lit.trim().length < 12 });
        }
        return out;
    }

    function exactOrMonth(s) {
        if (Object.prototype.hasOwnProperty.call(exact, s)) { return exact[s]; }
        // Türkçe sayı biçimi: "%36,8" → "36.8%", "9,2" → "9.2"
        var num = /^(%?)(\d{1,3}(?:\.\d{3})*|\d+)(?:,(\d{1,2}))?$/.exec(s);
        if (num && (num[1] || num[3])) {
            var n = num[2].replace(/\./g, ',') + (num[3] ? '.' + num[3] : '');
            return num[1] ? n + '%' : n;
        }
        if (MONTH_RE.test(s)) {
            return s.replace(new RegExp(Object.keys(MONTHS).join('|'), 'g'), function (w) { return MONTHS[w]; });
        }
        return null;
    }

    function byPattern(s, depth) {
        for (var i = 0; i < patterns.length; i++) {
            var p = patterns[i];
            var m = p.re.exec(s);
            if (!m) { continue; }
            var vals = {};
            var ok = true;
            for (var j = 0; j < p.order.length; j++) {
                var v = m[j + 1];
                // Kısa kalıplarda ("{0} talep") yer tutucu bir sayı / kod olmalı:
                // "Kapanan talep" gibi düz metin yanlış eşleşmesin
                if (!p.loose) {
                    // Yer tutucu başka bir cümle parçasını yutmasın
                    if (v.length > 60 || v.indexOf(' · ') >= 0 || /[.:;!?]\s/.test(v)) { ok = false; break; }
                    // Kısa kalıplarda ("{0} talep") yer tutucu sayı / kod ya da
                    // sözlükteki bir değer olmalı: "Kapanan talep" yanlış eşleşmesin
                    if (p.short && !/[\d#%]/.test(v) && !/^[A-Z]{2,}-\d/.test(v) && exactOrMonth(v) == null) { ok = false; break; }
                }
                vals[p.order[j]] = depth < 2 ? (translate(v, depth + 1) || v) : v;
            }
            if (!ok) { continue; }
            return p.en.replace(/\{(\d+)\}/g, function (_, n) { return vals[n] != null ? vals[n] : ''; });
        }
        return null;
    }

    // Parça parça çeviri. Önce cümlelere bölünür ("Talep 5 dakikadır
    // gecikmede. Atanan: Ayşe."), her cümle sözlükte aranır; bulunamayan cümle
    // ayraçlardan ("Kritik · Yüksek risk", "• Orta: ilk yanıt 30 dk") bölünür.
    var SENTENCE = /((?<=[.!?])\s+)/;
    var SPLIT = /(\s+·\s+|:\s+|,\s+|\s+—\s+|\s+–\s+|\s+→\s+|\s*\/\s*|\s*\(\s*|\s*\)\s*|^\s*[•\-]\s+|\n)/;
    function bySplit(s, re, inner) {
        var parts = s.split(re);
        if (parts.length < 2) { return null; }
        var changed = false;
        for (var i = 0; i < parts.length; i += 2) {
            var piece = parts[i];
            if (!piece || !LETTERS.test(piece)) { continue; }
            var t = exactOrMonth(piece) || byPattern(piece, 1) || (inner ? inner(piece) : null);
            if (t) { parts[i] = t; changed = true; }
        }
        return changed ? parts.join('') : null;
    }
    function byPieces(s) {
        return bySplit(s, SENTENCE, function (sent) { return bySplit(sent, SPLIT); }) || bySplit(s, SPLIT);
    }

    var cache = Object.create(null);
    function translate(s, depth) {
        if (!s || !LETTERS.test(s)) { return null; }
        return exactOrMonth(s) || byPattern(s, depth || 0) || (depth ? null : byPieces(s));
    }

    function translateLoose(raw) {
        var key = raw.replace(/\s+/g, ' ').trim();
        if (!key || !LETTERS.test(key)) { return null; }
        var lead = /^\s*/.exec(raw)[0], trail = /\s*$/.exec(raw)[0];
        var t = key in cache ? cache[key] : null;
        if (t == null) { t = exactOrMonth(key) || byPattern(key, 0); }
        if (t == null) {
            // Görünümde birkaç satıra yayılmış metin: satır satır (sözlük de
            // satır satır çıkarıldı), sonra cümle / parça
            var lines = raw.split('\n').map(function (l) { return l.trim(); }).filter(Boolean);
            if (lines.length > 1) {
                var any = false;
                lines = lines.map(function (l) {
                    var lt = translate(l);
                    if (lt != null) { any = true; return lt; }
                    return l;
                });
                if (any) { t = lines.join(raw.indexOf('\n\n') >= 0 || /\n\s*[•\-\d]/.test(raw) ? '\n' : ' '); }
            }
        }
        if (t == null) { t = byPieces(key); }
        cache[key] = t;
        return t == null ? null : lead + t + trail;
    }

    window.sdT = function (s) { return translateLoose(String(s)) || s; };

    var SKIP = { SCRIPT: 1, STYLE: 1, TEXTAREA: 1, CODE: 1, PRE: 1, NOSCRIPT: 1, TEMPLATE: 1 };
    var ATTRS = ['placeholder', 'title', 'aria-label', 'alt', 'data-confirm', 'data-bs-original-title', 'label'];
    var done_ = new WeakMap();

    function skipped(el) {
        for (var e = el; e && e.nodeType === 1; e = e.parentElement) {
            if (SKIP[e.tagName] || e.hasAttribute('data-no-i18n') || e.isContentEditable) { return true; }
        }
        return false;
    }

    function doText(node) {
        var v = node.nodeValue;
        if (done_.get(node) === v) { return; }
        if (!node.parentElement || skipped(node.parentElement)) { return; }
        var t = translateLoose(v);
        if (t != null && t !== v) { node.nodeValue = t; }
        done_.set(node, node.nodeValue);
    }

    function doAttrs(el) {
        if (el.hasAttribute('data-no-i18n')) { return; }
        for (var i = 0; i < ATTRS.length; i++) {
            var a = ATTRS[i];
            if (el.hasAttribute(a)) {
                var v = el.getAttribute(a), t = translateLoose(v);
                if (t != null && t !== v) { el.setAttribute(a, t); }
            }
        }
        // Doğrulama mesajları (jQuery unobtrusive)
        for (var j = 0; j < el.attributes.length; j++) {
            var at = el.attributes[j];
            if (at.name.indexOf('data-val-') === 0 && LETTERS.test(at.value)) {
                var tt = translateLoose(at.value);
                if (tt != null && tt !== at.value) { el.setAttribute(at.name, tt); }
            }
        }
        // Düğme değerleri (kullanıcı verisi değil)
        if (el.tagName === 'INPUT' && /^(submit|button|reset)$/i.test(el.type) && el.value) {
            var bv = translateLoose(el.value);
            if (bv != null) { el.value = bv; }
        }
    }

    function walk(rootNode) {
        if (rootNode.nodeType === 3) { doText(rootNode); return; }
        if (rootNode.nodeType !== 1) { return; }
        if (SKIP[rootNode.tagName]) { if (!skipped(rootNode.parentElement || rootNode)) { doAttrs(rootNode); } return; }
        if (skipped(rootNode)) { return; }
        doAttrs(rootNode);
        var w = document.createTreeWalker(rootNode, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
            acceptNode: function (n) {
                if (n.nodeType === 1) {
                    // TEXTAREA içeriği çevrilmez ama placeholder / title çevrilir
                    if (SKIP[n.tagName] && !n.hasAttribute('data-no-i18n')) { doAttrs(n); }
                    return (SKIP[n.tagName] || n.hasAttribute('data-no-i18n')) ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT;
                }
                return NodeFilter.FILTER_ACCEPT;
            }
        });
        var n;
        while ((n = w.nextNode())) {
            if (n.nodeType === 3) { doText(n); } else { doAttrs(n); }
        }
    }

    function translateTitle() {
        var t = translateLoose(document.title);
        if (t) { document.title = t; }
    }

    var origConfirm = window.confirm, origAlert = window.alert;
    window.confirm = function (m) { return origConfirm.call(window, window.sdT(m)); };
    window.alert = function (m) { return origAlert.call(window, window.sdT(m)); };

    // Chart.js etiketleri tuvale çizildiği için DOM'dan çevrilemez:
    // grafik nesnelerinin etiketleri çevrilip yeniden çizilir
    function translateCharts() {
        var C = window.Chart;
        if (!C || !C.instances) { return; }
        var list = Array.isArray(C.instances) ? C.instances : Object.keys(C.instances).map(function (k) { return C.instances[k]; });
        list.forEach(function (ch) {
            var d = ch && ch.data;
            if (!d) { return; }
            var changed = false;
            if (Array.isArray(d.labels)) {
                d.labels = d.labels.map(function (l) {
                    var t = typeof l === 'string' ? translateLoose(l) : null;
                    if (t) { changed = true; return t; }
                    return l;
                });
            }
            (d.datasets || []).forEach(function (ds) {
                var t = typeof ds.label === 'string' ? translateLoose(ds.label) : null;
                if (t) { ds.label = t; changed = true; }
            });
            if (changed) { ch.update(); }
        });
    }

    function start() {
        root.setAttribute('lang', 'en');
        translateTitle();
        walk(document.body);
        wireToggles();
        translateCharts();
        // Grafikler sayfa sonundaki betiklerle biraz sonra da kurulabilir
        setTimeout(translateCharts, 600);
        document.addEventListener('sd:themechange', function () { setTimeout(translateCharts, 50); });
        done();
        new MutationObserver(function (muts) {
            for (var i = 0; i < muts.length; i++) {
                var m = muts[i];
                if (m.type === 'characterData') { doText(m.target); }
                else if (m.type === 'attributes') { if (m.target.nodeType === 1 && !skipped(m.target)) { doAttrs(m.target); } }
                else { for (var j = 0; j < m.addedNodes.length; j++) { walk(m.addedNodes[j]); } }
            }
        }).observe(document.body, {
            childList: true, subtree: true, characterData: true,
            attributes: true, attributeFilter: ATTRS.concat(['data-val-required'])
        });
    }

    var link = document.getElementById('sd-i18n-dict');
    var url = link ? link.href : '/i18n/en.json';
    fetch(url, { credentials: 'same-origin' })
        .then(function (r) { if (!r.ok) { throw new Error(r.status); } return r.json(); })
        .then(function (d) {
            exact = d.exact || {};
            patterns = compile(d.patterns || []);
            if (document.readyState === 'loading') {
                document.addEventListener('DOMContentLoaded', start);
            } else { start(); }
        })
        .catch(function () { done(); wireToggles(); });
})();
