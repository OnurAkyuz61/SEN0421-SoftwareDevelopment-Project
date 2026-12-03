// Talep listesi: çoklu seçim + toplu atama (POST /Tickets/BulkAssign JSON)
(function () {
    'use strict';

    var root = document.getElementById('bulkAssignBar');
    if (!root) return;

    var url = root.getAttribute('data-url') || '/Tickets/BulkAssign';
    var selectAll = document.getElementById('bulkSelectAll');
    var countEl = document.getElementById('bulkSelectedCount');
    var assignee = document.getElementById('bulkAssignee');
    var btnAssign = document.getElementById('bulkAssignBtn');
    var btnClear = document.getElementById('bulkUnassignBtn');
    var msg = document.getElementById('bulkAssignMsg');

    function boxes() {
        return Array.prototype.slice.call(document.querySelectorAll('.ticket-select:not(:disabled)'));
    }

    function selectedIds() {
        return boxes().filter(function (b) { return b.checked; }).map(function (b) { return parseInt(b.value, 10); });
    }

    function sync() {
        var ids = selectedIds();
        var n = ids.length;
        if (countEl) countEl.textContent = String(n);
        root.hidden = n === 0;
        if (selectAll) {
            var all = boxes();
            selectAll.checked = all.length > 0 && all.every(function (b) { return b.checked; });
            selectAll.indeterminate = n > 0 && n < all.length;
        }
        if (msg) msg.textContent = '';
    }

    function setBusy(busy) {
        if (btnAssign) btnAssign.disabled = busy;
        if (btnClear) btnClear.disabled = busy;
        if (assignee) assignee.disabled = busy;
    }

    async function post(assigneeId) {
        var ids = selectedIds();
        if (ids.length === 0) return;
        setBusy(true);
        try {
            var res = await fetch(url, {
                method: 'POST',
                credentials: 'same-origin',
                headers: {
                    'Accept': 'application/json',
                    'Content-Type': 'application/json'
                },
                body: JSON.stringify({ ticketIds: ids, assigneeId: assigneeId })
            });
            var data = null;
            try { data = await res.json(); } catch (_) { /* ignore */ }
            if (!res.ok) {
                if (msg) msg.textContent = (data && data.error) || ('Atama başarısız (' + res.status + ')');
                return;
            }
            if (msg) {
                msg.textContent = (data.assigned || 0) + ' talep güncellendi'
                    + (data.skippedIds && data.skippedIds.length
                        ? '; ' + data.skippedIds.length + ' atlandı (kapalı / aynı kişi)'
                        : '') + '.';
            }
            window.setTimeout(function () { window.location.reload(); }, 700);
        } catch (e) {
            if (msg) msg.textContent = 'Bağlantı hatası; tekrar deneyin.';
        } finally {
            setBusy(false);
        }
    }

    document.addEventListener('change', function (e) {
        var t = e.target;
        if (!(t instanceof HTMLInputElement)) return;
        if (t.id === 'bulkSelectAll') {
            boxes().forEach(function (b) { b.checked = t.checked; });
            sync();
            return;
        }
        if (t.classList.contains('ticket-select')) sync();
    });

    if (btnAssign) {
        btnAssign.addEventListener('click', function () {
            var v = assignee && assignee.value ? parseInt(assignee.value, 10) : NaN;
            if (!v) {
                if (msg) msg.textContent = 'Personel seçin.';
                return;
            }
            post(v);
        });
    }
    if (btnClear) {
        btnClear.addEventListener('click', function () {
            if (!window.confirm('Seçilen taleplerin ataması kaldırılsın mı?')) return;
            post(null);
        });
    }

    sync();
})();
