// DESTEK ASİSTANI (chatbot) — Views/Shared/_ChatbotPartial.cshtml ile çalışır.
//
//   • Mesaj POST /Chatbot/Ask'e JSON gider; cevap makale bağlantılarıyla gösterilir.
//   • Gönderim sürerken giriş alanı ve düğmeler kilitlenir (çift gönderim olmaz).
//   • Hatalar (429 / 400 / 401 / sunucu / ağ) Türkçe mesajla balonda gösterilir.
//   • Hızlı yanıt çipleri: Talep oluştur, Talebim ne durumda?, SLA süreleri.
//   • Sunucudan gelen metin her zaman textContent ile yazılır (HTML olarak işlenmez).
(function () {
    'use strict';

    const panel = document.getElementById('chatPanel');
    if (!panel) return;

    const urls = panel.dataset;
    const body = panel.querySelector('[data-chat-body]');
    const form = panel.querySelector('[data-chat-form]');
    const input = form.querySelector('input');
    const sendBtn = form.querySelector('button[type="submit"]');
    const resetBtn = panel.querySelector('[data-chat-reset]');
    const chips = panel.querySelectorAll('[data-chip]');

    const GREETING = 'Merhaba! Ben ServiceDesk destek asistanıyım. Sorununuzu yazın, bilgi bankasında sizin için arayayım.';

    let busy = false;    // istek sürüyor mu (çift gönderim engeli)
    let asked = false;   // bu sohbette soru soruldu mu (talep taslağı için)

    // ───── Balonlar ───────────────────────────────────────────────────

    function el(tag, className, text) {
        const e = document.createElement(tag);
        if (className) e.className = className;
        if (text != null) e.textContent = text;
        return e;
    }

    function time() {
        return new Date().toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' });
    }

    // Satır sonlarını koruyarak düz metin yazar
    function writeText(target, text) {
        String(text || '').split('\n').forEach(function (line, i) {
            if (i > 0) target.appendChild(document.createElement('br'));
            target.appendChild(document.createTextNode(line));
        });
    }

    function botAvatar() {
        const avatar = el('span', 'chat-avatar sm');
        avatar.appendChild(el('i', 'bi bi-robot'));
        return avatar;
    }

    function addMessage(isUser, fill) {
        const row = el('div', isUser ? 'msg-row me' : 'msg-row');
        if (!isUser) row.appendChild(botAvatar());

        const wrap = el('div');
        const msg = el('div', isUser ? 'msg user' : 'msg bot');
        fill(msg);
        wrap.appendChild(msg);
        wrap.appendChild(el('div', isUser ? 'msg-time text-end' : 'msg-time', time()));
        row.appendChild(wrap);

        body.appendChild(row);
        body.scrollTop = body.scrollHeight;
        return msg;
    }

    function userSay(text) {
        return addMessage(true, function (m) { writeText(m, text); });
    }

    function botSay(text, extra) {
        return addMessage(false, function (m) {
            writeText(m, text);
            if (extra) extra(m);
        });
    }

    function botError(text) {
        botSay(text).classList.add('msg-error');
    }

    function showTyping() {
        const row = el('div', 'msg-row');
        const dots = el('div', 'msg bot typing');
        dots.setAttribute('aria-label', 'Asistan yazıyor');
        for (let i = 0; i < 3; i++) dots.appendChild(el('span'));
        row.appendChild(botAvatar());
        row.appendChild(dots);
        body.appendChild(row);
        body.scrollTop = body.scrollHeight;
        return row;
    }

    // items: [{ text, href }]
    function linkList(target, items) {
        if (!items || !items.length) return;
        const ul = el('ul', 'chat-links');
        items.forEach(function (it) {
            const li = el('li');
            const a = el('a', null, it.text);
            a.href = it.href;
            li.appendChild(a);
            ul.appendChild(li);
        });
        target.appendChild(ul);
    }

    function note(target, text) {
        target.appendChild(el('div', 'chat-note', text));
    }

    function actionLink(target, text, href, primary) {
        const a = el('a', 'btn btn-sm mt-2 me-1 ' + (primary ? 'btn-primary' : 'btn-light border'), text);
        a.href = href;
        target.appendChild(a);
    }

    // ───── Sunucu istekleri ───────────────────────────────────────────

    function setBusy(on) {
        busy = on;
        input.disabled = on;
        sendBtn.disabled = on;
        resetBtn.disabled = on;
        chips.forEach(function (c) { c.disabled = on; });
    }

    // JSON isteği. Hata durumunda Türkçe mesajlı Error fırlatır.
    async function request(url, method, payload) {
        const options = {
            method: method,
            credentials: 'same-origin',
            headers: { 'Accept': 'application/json' }
        };
        if (payload !== undefined) {
            options.headers['Content-Type'] = 'application/json';
            options.body = JSON.stringify(payload);
        }

        let res;
        try {
            res = await fetch(url, options);
        } catch (e) {
            throw new Error('Sunucuya ulaşılamadı. İnternet bağlantınızı kontrol edip tekrar deneyin.');
        }

        // Oturum düşmüşse sayfa uçları giriş ekranına yönlendirir (HTML döner)
        if (res.redirected || res.status === 401) {
            throw new Error('Oturumunuzun süresi doldu. Sayfayı yenileyip yeniden giriş yapın.');
        }

        let data = null;
        try { data = await res.json(); } catch (e) { data = null; }

        if (res.ok && data) return data;

        const serverMessage = data && data.error;
        if (res.status === 429) throw new Error(serverMessage || 'Çok fazla mesaj gönderdiniz. Lütfen biraz bekleyip tekrar deneyin.');
        if (res.status === 400) throw new Error(serverMessage || 'Sorunuz çok kısa. Lütfen en az 3 karakter yazın.');
        if (res.status === 403) throw new Error(serverMessage || 'Bu işlem için yetkiniz yok.');
        throw new Error('Sunucuda bir hata oluştu. Lütfen biraz sonra tekrar deneyin.');
    }

    // Kilit + "yazıyor" göstergesi + hata yakalama: tüm istekler buradan geçer
    async function run(task) {
        if (busy) return;
        setBusy(true);
        const typing = showTyping();
        try {
            await task();
        } catch (e) {
            botError(e.message);
        } finally {
            typing.remove();
            setBusy(false);
            input.focus();
        }
    }

    // ───── Soru ───────────────────────────────────────────────────────

    function ask(question) {
        question = (question || '').trim();
        if (busy || !question) return;
        if (question.length < 3) {
            botError('Lütfen sorunuzu en az 3 karakterle yazın.');
            return;
        }

        userSay(question);
        input.value = '';
        asked = true;

        run(async function () {
            const data = await request(urls.askUrl, 'POST', { question: question });
            botSay(data.text, function (m) {
                linkList(m, (data.articles || []).map(function (a) {
                    return { text: a.title, href: a.url };
                }));
                if (data.info) note(m, data.info);
                if (!data.answered && data.createTicketUrl) actionLink(m, 'Talep oluştur', data.createTicketUrl, true);
                feedbackButtons(m, question);
            });
        });
    }

    // Faydalı / faydasız. Faydasız bulunan soru "Cevapsız sorular" listesine düşer.
    function feedbackButtons(target, question) {
        const box = el('div', 'chat-feedback');
        box.appendChild(el('span', null, 'Bu cevap işinize yaradı mı?'));

        [[true, 'bi-hand-thumbs-up', 'Faydalı'], [false, 'bi-hand-thumbs-down', 'Faydasız']].forEach(function (b) {
            const btn = el('button', 'chat-rate');
            btn.type = 'button';
            btn.title = b[2];
            btn.setAttribute('aria-label', b[2]);
            btn.appendChild(el('i', 'bi ' + b[1]));
            btn.addEventListener('click', async function () {
                box.querySelectorAll('button').forEach(function (x) { x.disabled = true; });
                try {
                    const data = await request(urls.feedbackUrl, 'POST', { question: question, helpful: b[0] });
                    box.textContent = data.message;
                } catch (e) {
                    box.textContent = e.message;
                }
            });
            box.appendChild(btn);
        });

        target.appendChild(box);
    }

    // ───── Hızlı yanıt çipleri ────────────────────────────────────────

    // Talep oluştur: sohbet varsa taslak önerilir (onay kullanıcıda), yoksa boş form açılır
    function createTicket() {
        if (!asked) {
            window.location.href = urls.createUrl;
            return;
        }

        userSay('Talep oluştur');
        run(async function () {
            const data = await request(urls.suggestUrl, 'POST', {});
            if (!data.suggested) {
                window.location.href = data.createUrl || urls.createUrl;
                return;
            }

            botSay('Konuşmamıza göre şöyle bir talep hazırladım. Formu bununla doldurayım mı?', function (m) {
                const card = el('div', 'chat-card');
                card.appendChild(el('div', 'fw-semibold', data.title));
                if (data.category) card.appendChild(el('div', 'small text-muted', 'Kategori: ' + data.category));
                const desc = el('div', 'small mt-1');
                writeText(desc, data.description);
                card.appendChild(desc);
                m.appendChild(card);

                actionLink(m, 'Formu doldur', data.fillUrl, true);
                actionLink(m, 'Boş form aç', data.createUrl || urls.createUrl, false);
            });
        });
    }

    // Talebim ne durumda? → api/portal/tickets (yalnızca kullanıcının kendi talepleri)
    function ticketStatus() {
        userSay('Talebim ne durumda?');
        run(async function () {
            const data = await request(urls.ticketsUrl + '?page=1&pageSize=5', 'GET');
            const items = data.items || [];
            if (!items.length) {
                botSay('Henüz açtığınız bir talep yok.', function (m) {
                    actionLink(m, 'Talep oluştur', urls.createUrl, true);
                });
                return;
            }

            botSay('Son talepleriniz:', function (m) {
                linkList(m, items.map(function (t) {
                    let text = t.number + ' · ' + t.title + ' — ' + t.statusText;
                    if (t.isOpen && t.isSlaBreached) text += ' (SLA aşıldı)';
                    return { text: text, href: urls.ticketUrl + t.id };
                }));
            });
        });
    }

    // SLA süreleri → yürürlükteki SLA politikaları
    function slaTimes() {
        userSay('SLA süreleri');
        run(async function () {
            const data = await request(urls.slaUrl, 'GET');
            const items = data.items || [];
            if (!items.length) {
                botSay('Tanımlı bir SLA politikası bulunamadı.');
                return;
            }

            const lines = items.map(function (p) {
                return '• ' + p.priority + (p.type ? ' (' + p.type + ')' : '') +
                    ': ilk yanıt ' + p.firstResponse + ', çözüm ' + p.resolution + ' — ' + p.hours;
            });
            botSay('Önceliğe göre hedef süreler:\n' + lines.join('\n'));
        });
    }

    // ───── Yeni sohbet ────────────────────────────────────────────────

    async function resetChat() {
        if (busy) return;
        setBusy(true);
        try {
            await request(urls.resetUrl, 'POST', {});
            body.textContent = '';
            asked = false;
            botSay(GREETING);
        } catch (e) {
            botError(e.message);
        } finally {
            setBusy(false);
            input.focus();
        }
    }

    // ───── Olaylar ────────────────────────────────────────────────────

    form.addEventListener('submit', function (e) {
        e.preventDefault();
        ask(input.value);
    });

    resetBtn.addEventListener('click', resetChat);

    chips.forEach(function (chip) {
        chip.addEventListener('click', function () {
            if (busy) return;
            const kind = chip.dataset.chip;
            if (kind === 'create') createTicket();
            else if (kind === 'status') ticketStatus();
            else if (kind === 'sla') slaTimes();
        });
    });

    // ───── Odak yönetimi (SDS-300) ────────────────────────────────────
    // Panel role="dialog" taşıyor ama modal değil: sayfanın geri kalanı
    // kullanılabilir kalıyor. Yine de klavye kullanıcısı için üç şey şart:
    //   1. Panel açılınca odak panelin İÇİNE girer (yazma alanı).
    //   2. Esc paneli kapatır.
    //   3. Kapanınca odak paneli AÇAN düğmeye döner — yoksa odak sayfanın
    //      en başına düşüyor ve kullanıcı yerini kaybediyordu.
    const fab = document.querySelector('[data-chat-fab]');
    let odakGeriDonsun = false;

    panel.addEventListener('shown.bs.collapse', function () {
        odakGeriDonsun = true;
        input.focus();
    });

    panel.addEventListener('hidden.bs.collapse', function () {
        if (odakGeriDonsun && fab) fab.focus();
        odakGeriDonsun = false;
    });

    panel.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape') return;
        e.stopPropagation();           // yönetim panelinde sidebar kapatma kuralı tetiklenmesin
        if (window.bootstrap) {
            bootstrap.Collapse.getOrCreateInstance(panel).hide();
        }
    });

    botSay(GREETING);
})();
