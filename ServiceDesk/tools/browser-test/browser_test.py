#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
ServiceDesk — TÜM SİTE TARAYICI TESTİ (SDS bug-bash haftası)

Ne yapar?
  Çalışan uygulamaya (varsayılan http://localhost:5220) bağlanır ve her
  tarayıcıda, her rolle (Kullanıcı / Destek / Yönetici) sitedeki bütün
  bağlantıları gezer. Her sayfada:
    • HTTP durum kodu (404, 500 …)
    • Tarayıcı konsolundaki JavaScript hataları ve uyarıları
    • Yakalanmamış JavaScript istisnaları (pageerror)
    • Yüklenemeyen dosyalar (CSS / JS / görsel / yazı tipi → 404 vb.)
    • İçerik Güvenlik Politikası (CSP) ihlalleri
    • Kırık bağlantılar (sayfadaki her <a href> ayrıca istenir)
    • CSV indirme uçları (durum kodu + içerik türü)
    • Ekran görüntüsü
  Sonunda:
    results/report.html     → göz atılabilir rapor (ekran görüntüleriyle)
    results/bugs.csv        → hata listesi şablonuna (Sheets) yapıştırılacak satırlar
    results/pages.csv       → gezilen her sayfa × tarayıcı × rol
    results/screens/…png    → ekran görüntüleri

Tarayıcılar:
  chromium  → Chrome
  firefox   → Firefox
  webkit    → Safari'nin motoru (Windows'ta gerçek Safari yoktur; Mac'i olan
              ekip üyesi aynı script'i --browser webkit ile, ayrıca gerçek
              Safari'de elle kontrol listesini çalıştırmalı)
  msedge    → Bilgisayardaki Microsoft Edge (Windows'ta kurulu gelir)

Kurulum (bir kez):
  pip install playwright
  python -m playwright install chromium firefox webkit

Çalıştırma:
  1) Uygulamayı başlat (ServiceDesk/ServiceDesk klasöründe):  dotnet run
     (Development ortamı: giriş için DevLogin düğmeleri kullanılır)
  2) Başka bir pencerede:
       python browser_test.py
     Seçenekler:
       --url http://localhost:5220
       --browser chromium firefox webkit msedge
       --role User Agent Admin
       --max-pages 120         (rol başına en fazla sayfa)
       --mobile                (ayrıca 390×844 telefon ekranıyla)

GÜVENLİK: Script yalnızca GET ile gezinir; form göndermez, silme / kapatma
gibi işlemleri TETİKLEMEZ. Çıkış (Logout) ve bilinen yan etkili GET uçları
atlanır. Yine de demo veritabanında çalıştırın (reset-demo ile sıfırlanabilir).
"""

from __future__ import annotations

import argparse
import asyncio
import csv
import html
import json
import os
import re
import sys
import time
from collections import deque
from dataclasses import dataclass, field, asdict
from urllib.parse import urljoin, urlparse, urldefrag

try:
    from playwright.async_api import async_playwright, Error as PwError
except ImportError:  # pragma: no cover
    print("Playwright kurulu değil. Önce:  pip install playwright  ve  python -m playwright install")
    sys.exit(2)

ROLLER = {
    "User": "user@servicedesk.local",
    "Agent": "agent@servicedesk.local",
    "Admin": "admin@servicedesk.local",
}
ROL_TR = {"User": "Kullanıcı", "Agent": "Destek", "Admin": "Yönetici", "Anonim": "Giriş yapmamış"}
TARAYICI_TR = {"chromium": "Chrome", "firefox": "Firefox", "webkit": "Safari (WebKit)", "msedge": "Edge"}

# Gezinmede atlanan adresler: oturumu kapatan ya da durumu değiştiren GET'ler
ATLA = [
    re.compile(r"/Account/Logout", re.I),
    re.compile(r"/Notifications/Open/", re.I),      # bildirimi okundu yapar
    re.compile(r"/Attachments/Get/", re.I),          # dosya: ayrıca durum koduyla kontrol edilir
    re.compile(r"/__test/", re.I),
]
# İndirme uçları: sayfa olarak açılmaz, istek olarak kontrol edilir
INDIRME = re.compile(r"(Csv|Export|/Attachments/Get/)", re.I)

# Rol başına başlangıç sayfaları (menüde olmayan ama önemli ekranlar da)
BASLANGIC = {
    "Anonim": ["/", "/Account/Login", "/Account/ForgotPassword", "/health", "/BoyleBirSayfaYok"],
    "User": ["/Portal", "/Portal/Create", "/Knowledge", "/Notifications", "/Profile"],
    "Agent": ["/Dashboard", "/Tickets", "/Approvals", "/Knowledge", "/Notifications", "/Profile",
              "/Reports/Escalations", "/Surveys", "/Nonconformities"],
    "Admin": ["/Dashboard", "/Tickets", "/Tickets/Archived", "/Users", "/Catalog", "/Approvals",
              "/Approvals/Delegations", "/ApprovalChainRules", "/EscalationRules", "/MessageQueue",
              "/Audit", "/Audit/OtpDeliveries", "/Reports/ManagementReview", "/Reports/Escalations",
              "/Reports/WorkMinutes", "/Reports/KnowledgeUsage", "/Reports/Nonconformities",
              "/Users/LoginAttempts", "/Surveys", "/Surveys/Templates", "/Chatbot/Unanswered",
              "/Profile"],
}

# Rolün GÖRMEMESİ gereken sayfalar: 200 dönerse yetki hatasıdır
YASAK = {
    "User": ["/Dashboard", "/Tickets", "/Users", "/Catalog", "/Audit", "/MessageQueue", "/EscalationRules"],
    "Agent": ["/Users/LoginAttempts", "/Catalog", "/Audit", "/MessageQueue", "/EscalationRules", "/ApprovalChainRules"],
}


@dataclass
class Bulgu:
    tarayici: str
    rol: str
    sayfa: str
    tur: str            # HTTP 404 / HTTP 500 / Konsol hatası / JS istisnası / Kaynak yüklenemedi / Kırık bağlantı / CSP ihlali / Yetki
    ayrinti: str
    ekran: str = ""
    oncelik: str = "Orta"


@dataclass
class Sayfa:
    tarayici: str
    rol: str
    adres: str
    durum: int
    sure_ms: int
    baslik: str
    konsol_hata: int
    ekran: str


@dataclass
class Sonuc:
    sayfalar: list[Sayfa] = field(default_factory=list)
    bulgular: list[Bulgu] = field(default_factory=list)
    _gorulen_bulgu: set = field(default_factory=set)

    def ekle(self, b: Bulgu):
        # Aynı hata aynı sayfada aynı tarayıcıda bir kez yazılsın
        anahtar = (b.tarayici, b.rol, b.sayfa, b.tur, b.ayrinti[:160])
        if anahtar in self._gorulen_bulgu:
            return
        self._gorulen_bulgu.add(anahtar)
        self.bulgular.append(b)


def oncelik_ver(tur: str, durum: int | None = None) -> str:
    if tur in ("JS istisnası", "Yetki") or (durum and durum >= 500):
        return "Yüksek"
    if tur in ("HTTP 404", "Kırık bağlantı", "Kaynak yüklenemedi", "CSP ihlali", "Konsol hatası"):
        return "Orta"
    return "Düşük"


def normalize(taban: str, href: str) -> str | None:
    if not href or href.startswith(("mailto:", "tel:", "javascript:", "data:", "#")):
        return None
    tam, _ = urldefrag(urljoin(taban, href))
    a, b = urlparse(tam), urlparse(taban)
    if (a.scheme, a.netloc) != (b.scheme, b.netloc):
        return None  # dış site
    yol = a.path + (("?" + a.query) if a.query else "")
    return yol or "/"


def atlanacak_mi(yol: str) -> bool:
    return any(p.search(yol) for p in ATLA)


def dosya_adi(*parcalar: str) -> str:
    s = "_".join(parcalar)
    s = re.sub(r"[^A-Za-z0-9._-]+", "_", s).strip("_")
    return (s or "sayfa")[:150] + ".png"


async def giris_yap(page, taban: str, rol: str) -> bool:
    """Development'taki DevLogin düğmesiyle (şifresiz) giriş."""
    await page.goto(taban + "/Account/Login", wait_until="domcontentloaded")
    dugme = page.locator(f'button[name="email"][value="{ROLLER[rol]}"]')
    if await dugme.count() == 0:
        print(f"  ! {rol}: giriş sayfasında DevLogin düğmesi yok. Uygulama Development ortamında "
              f"ve bu bilgisayarda (localhost) çalışıyor olmalı.")
        return False
    await dugme.first.click()
    await page.wait_for_load_state("domcontentloaded")
    return "/Account/Login" not in page.url


async def tara(pw, tarayici: str, rol: str, args, sonuc: Sonuc, ekran_klasoru: str):
    taban = args.adres.rstrip("/")
    tr_ad = TARAYICI_TR.get(tarayici, tarayici)
    print(f"\n=== {tr_ad} · {ROL_TR[rol]} ===")

    if tarayici == "msedge":
        browser = await pw.chromium.launch(channel="msedge", headless=not args.goster)
    else:
        browser = await getattr(pw, tarayici).launch(headless=not args.goster)

    boyut = {"width": 390, "height": 844} if args.mobil else {"width": 1366, "height": 900}
    ctx = await browser.new_context(viewport=boyut, locale="tr-TR", ignore_https_errors=True,
                                    is_mobile=bool(args.mobil) and tarayici != "firefox")
    page = await ctx.new_page()

    simdiki = {"adres": ""}

    def bulgu(tur, ayrinti, durum=None, sayfa=None, ekran=""):
        sonuc.ekle(Bulgu(tr_ad, ROL_TR[rol], sayfa or simdiki["adres"], tur, ayrinti, ekran,
                         oncelik_ver(tur, durum)))

    def konsol(msg):
        metin = msg.text or ""
        if msg.type == "error":
            if "Content Security Policy" in metin or "Content-Security-Policy" in metin:
                bulgu("CSP ihlali", metin[:500])
            elif "favicon" in metin.lower() or metin.startswith("Failed to load resource"):
                # Yüklenemeyen kaynak zaten "Kaynak yüklenemedi" / "HTTP 404" olarak yazılıyor
                return
            else:
                bulgu("Konsol hatası", metin[:500])
        elif msg.type == "warning" and ("Content Security Policy" in metin or "deprecated" in metin.lower()):
            bulgu("Konsol uyarısı", metin[:500])

    page.on("console", konsol)
    page.on("pageerror", lambda e: bulgu("JS istisnası", str(e)[:500]))

    def yanit(resp):
        try:
            if resp.status >= 400 and resp.request.resource_type in ("stylesheet", "script", "image", "font", "fetch", "xhr"):
                bulgu("Kaynak yüklenemedi", f"{resp.status} {resp.request.resource_type}: {resp.url}", resp.status)
        except Exception:
            pass

    page.on("response", yanit)
    page.on("requestfailed", lambda req: bulgu("Kaynak yüklenemedi",
                                               f"{req.resource_type}: {req.url} ({req.failure})")
            if req.resource_type in ("stylesheet", "script", "font") else None)

    # CSP ihlallerini sayfa içinden de topla (Firefox konsola farklı yazar)
    await ctx.add_init_script("""
        window.__csp = [];
        document.addEventListener('securitypolicyviolation', e =>
            window.__csp.push(e.violatedDirective + ' → ' + (e.blockedURI || 'inline')));
    """)

    if rol != "Anonim":
        simdiki["adres"] = "/Account/Login (giriş ve ilk açılan sayfa)"
        if not await giris_yap(page, taban, rol):
            bulgu("Giriş", "DevLogin ile giriş yapılamadı; bu rolün taraması atlandı.", sayfa="/Account/Login")
            await browser.close()
            return

    kuyruk = deque(BASLANGIC[rol])
    gorulen: set[str] = set()
    link_durum: dict[str, int] = {}
    sayi = 0

    while kuyruk and sayi < args.en_fazla:
        yol = kuyruk.popleft()
        if yol in gorulen or atlanacak_mi(yol):
            continue
        gorulen.add(yol)

        if INDIRME.search(yol):
            # İndirme: sayfa açılmaz, istek atılır
            try:
                r = await ctx.request.get(taban + yol)
                tur = r.headers.get("content-type", "")
                if r.status >= 400:
                    bulgu("Kırık bağlantı", f"İndirme {r.status}: {yol}", r.status, sayfa=yol)
                elif "csv" in yol.lower() and "csv" not in tur and "octet" not in tur:
                    bulgu("CSV indirme", f"İçerik türü beklenmedik: {tur} ({yol})", sayfa=yol)
            except PwError as e:
                bulgu("Kırık bağlantı", f"İndirme isteği başarısız: {yol} ({e})", sayfa=yol)
            continue

        simdiki["adres"] = yol
        sayi += 1
        bas = time.perf_counter()
        try:
            resp = await page.goto(taban + yol, wait_until="networkidle", timeout=30000)
        except PwError as e:
            bulgu("Sayfa açılamadı", str(e)[:300])
            continue
        sure = int((time.perf_counter() - bas) * 1000)
        durum = resp.status if resp else 0
        son_yol = normalize(taban, page.url) or yol

        # Giriş sayfasına düştüyse oturum düşmüş demektir (yasak sayfa değilse hata)
        if rol != "Anonim" and "/Account/Login" in page.url and yol not in YASAK.get(rol, []):
            bulgu("Oturum düştü", f"{yol} açılırken giriş sayfasına yönlendirildi", sayfa=yol)
            if not await giris_yap(page, taban, rol):
                break

        if durum >= 500:
            bulgu(f"HTTP {durum}", f"Sunucu hatası: {yol}", durum)
        elif durum == 404 and yol != "/BoyleBirSayfaYok":
            bulgu("HTTP 404", f"Sayfa bulunamadı: {yol}", durum)

        # Rolün açmaması gereken sayfa açıldı mı?
        if yol in YASAK.get(rol, []) and durum == 200 and normalize(taban, page.url) == yol:
            bulgu("Yetki", f"{ROL_TR[rol]} rolü {yol} sayfasını açabildi (açmamalı)", 403)

        try:
            csp = await page.evaluate("window.__csp || []")
            for c in csp:
                bulgu("CSP ihlali", c)
        except PwError:
            pass

        baslik = ""
        try:
            baslik = (await page.title()) or ""
        except PwError:
            pass

        ekran = ""
        if not args.ekransiz:
            ekran = dosya_adi(tarayici, rol, "mobil" if args.mobil else "", yol)
            try:
                await page.screenshot(path=os.path.join(ekran_klasoru, ekran), full_page=True)
            except PwError:
                ekran = ""

        hata_sayisi = sum(1 for b in sonuc.bulgular if b.sayfa == yol and b.tarayici == tr_ad
                          and b.rol == ROL_TR[rol] and b.tur in ("Konsol hatası", "JS istisnası"))
        sonuc.sayfalar.append(Sayfa(tr_ad, ROL_TR[rol], yol, durum, sure, baslik, hata_sayisi, ekran))
        print(f"  {durum}  {sure:>5} ms  {yol}")

        # Sayfadaki bağlantılar
        try:
            hrefler = await page.eval_on_selector_all("a[href]", "els => els.map(e => e.getAttribute('href'))")
        except PwError:
            hrefler = []
        for h in hrefler:
            n = normalize(taban + son_yol, h)
            if not n or atlanacak_mi(n):
                continue
            if n not in gorulen:
                kuyruk.append(n)
            # Kırık bağlantı kontrolü (her hedef bir kez)
            if n not in link_durum:
                try:
                    r = await ctx.request.get(taban + n, max_redirects=5)
                    link_durum[n] = r.status
                except PwError:
                    link_durum[n] = 0
                if link_durum[n] >= 400 or link_durum[n] == 0:
                    bulgu("Kırık bağlantı", f"{son_yol} sayfasındaki bağlantı {n} → {link_durum[n] or 'yanıt yok'}",
                          link_durum[n], sayfa=son_yol)

    # Yasak sayfalar: başlangıç listesinde olmasa da tek tek dene
    for yol in YASAK.get(rol, []):
        if yol in gorulen:
            continue
        r = await ctx.request.get(taban + yol, max_redirects=0)
        if r.status == 200:
            bulgu("Yetki", f"{ROL_TR[rol]} rolü {yol} sayfasını açabildi (açmamalı)", 403, sayfa=yol)

    await browser.close()


def rapor_yaz(sonuc: Sonuc, klasor: str, args):
    # Bulguya, bulunduğu sayfanın ekran görüntüsünü bağla
    ekranlar = {(s.tarayici, s.rol, s.adres): s.ekran for s in sonuc.sayfalar if s.ekran}
    for b in sonuc.bulgular:
        if not b.ekran:
            b.ekran = ekranlar.get((b.tarayici, b.rol, b.sayfa), "")

    # Sayfalar
    with open(os.path.join(klasor, "pages.csv"), "w", newline="", encoding="utf-8-sig") as f:
        w = csv.writer(f, delimiter=";")
        w.writerow(["Tarayıcı", "Rol", "Adres", "HTTP", "Süre (ms)", "Başlık", "Konsol/JS hata", "Ekran"])
        for s in sonuc.sayfalar:
            w.writerow([s.tarayici, s.rol, s.adres, s.durum, s.sure_ms, s.baslik, s.konsol_hata, s.ekran])

    # Hata listesi şablonunun sütunları (docs/qa/hata-listesi-sablonu.csv ile aynı)
    with open(os.path.join(klasor, "bugs.csv"), "w", newline="", encoding="utf-8-sig") as f:
        w = csv.writer(f, delimiter=";")
        w.writerow(["Bug No", "Date found", "Found by", "Page / address", "Role", "Browser / device",
                    "Steps", "Expected result", "Actual result", "Screenshot", "Priority", "Type",
                    "Owner", "Status", "Fix (commit / PR)", "Regression test", "Source", "Note"])
        bugun = time.strftime("%d.%m.%Y")
        for i, b in enumerate(sonuc.bulgular, 1):
            adim = f"1) {b.rol} rolüyle giriş yap  2) {b.sayfa} adresini {b.tarayici} ile aç  3) Konsolu / ağ sekmesini izle"
            beklenen = {
                "HTTP 404": "Sayfa açılmalı (200)",
                "Kırık bağlantı": "Bağlantının hedefi açılmalı",
                "Kaynak yüklenemedi": "CSS/JS/görsel/yazı tipi yüklenmeli",
                "Konsol hatası": "Konsolda hata olmamalı",
                "JS istisnası": "JavaScript hatası olmamalı",
                "CSP ihlali": "Sayfa CSP'ye uymalı (engellenen içerik olmamalı)",
                "Yetki": "Erişim engellenmeli (giriş / yetki sayfası)",
                "Oturum düştü": "Oturum açık kalmalı",
            }.get(b.tur, "Hata olmamalı")
            w.writerow([f"TAR-{i:03d}", bugun, "tarayici_testi.py", b.sayfa, b.rol, b.tarayici, adim, beklenen,
                        f"{b.tur}: {b.ayrinti}", (f"results/screens/{b.ekran}" if b.ekran else ""), b.oncelik, b.tur,
                        "", "Yeni", "", "", "Tarayıcı taraması", ""])

    # HTML rapor
    satirlar = []
    for b in sonuc.bulgular:
        img = f'<a href="screens/{html.escape(b.ekran)}">görüntü</a>' if b.ekran else ""
        satirlar.append(f"<tr class='{html.escape(b.oncelik)}'><td>{html.escape(b.oncelik)}</td><td>{html.escape(b.tarayici)}</td>"
                        f"<td>{html.escape(b.rol)}</td><td><code>{html.escape(b.sayfa)}</code></td>"
                        f"<td>{html.escape(b.tur)}</td><td>{html.escape(b.ayrinti)}</td><td>{img}</td></tr>")
    ozet = {}
    for s in sonuc.sayfalar:
        ozet.setdefault((s.tarayici, s.rol), [0, 0])
        ozet[(s.tarayici, s.rol)][0] += 1
    for b in sonuc.bulgular:
        ozet.setdefault((b.tarayici, b.rol), [0, 0])
        ozet[(b.tarayici, b.rol)][1] += 1
    ozet_satir = "".join(f"<tr><td>{html.escape(t)}</td><td>{html.escape(r)}</td><td>{v[0]}</td>"
                         f"<td class='{'ok' if v[1] == 0 else 'bad'}'>{v[1]}</td></tr>" for (t, r), v in sorted(ozet.items()))
    galeri = "".join(f"<figure><a href='screens/{html.escape(s.ekran)}'><img loading='lazy' src='screens/{html.escape(s.ekran)}'></a>"
                     f"<figcaption>{html.escape(s.tarayici)} · {html.escape(s.rol)} · {html.escape(s.adres)} · {s.durum}</figcaption></figure>"
                     for s in sonuc.sayfalar if s.ekran)
    zaman = time.strftime("%d.%m.%Y %H:%M")
    belge = f"""<!doctype html><html lang="tr"><head><meta charset="utf-8"><title>Tarayıcı testi raporu</title>
<style>body{{font:14px/1.5 system-ui,sans-serif;margin:24px;color:#0f1c24}}table{{border-collapse:collapse;width:100%;margin:12px 0 28px}}
th,td{{border:1px solid #dfe5e3;padding:6px 8px;text-align:left;vertical-align:top}}th{{background:#f3f6f5}}
.Yüksek td:first-child{{color:#b42318;font-weight:700}}.ok{{color:#15803d;font-weight:700}}.bad{{color:#b42318;font-weight:700}}
code{{font-size:12px}}figure{{display:inline-block;width:260px;margin:6px;vertical-align:top}}figure img{{width:100%;border:1px solid #dfe5e3}}
figcaption{{font-size:12px;color:#5b6b73}}</style></head><body>
<h1>ServiceDesk · tarayıcı testi</h1><p>{zaman} · {html.escape(args.adres)} · {len(sonuc.sayfalar)} sayfa görüntüleme · {len(sonuc.bulgular)} bulgu</p>
<h2>Özet</h2><table><tr><th>Tarayıcı</th><th>Rol</th><th>Gezilen sayfa</th><th>Bulgu</th></tr>{ozet_satir}</table>
<h2>Bulgular</h2><table><tr><th>Öncelik</th><th>Tarayıcı</th><th>Rol</th><th>Sayfa</th><th>Tür</th><th>Ayrıntı</th><th></th></tr>
{''.join(satirlar) or '<tr><td colspan=7 class="ok">Bulgu yok</td></tr>'}</table>
<h2>Ekran görüntüleri</h2>{galeri}</body></html>"""
    with open(os.path.join(klasor, "report.html"), "w", encoding="utf-8") as f:
        f.write(belge)


async def ana(args):
    klasor = os.path.abspath(args.cikti)
    ekran_klasoru = os.path.join(klasor, "screens")
    os.makedirs(ekran_klasoru, exist_ok=True)
    sonuc = Sonuc()

    async with async_playwright() as pw:
        for tarayici in args.tarayici:
            for rol in ["Anonim"] + args.rol:
                try:
                    await tara(pw, tarayici, rol, args, sonuc, ekran_klasoru)
                except PwError as e:
                    msg = str(e).splitlines()[0]
                    print(f"  ! {TARAYICI_TR.get(tarayici, tarayici)} başlatılamadı: {msg}")
                    sonuc.ekle(Bulgu(TARAYICI_TR.get(tarayici, tarayici), ROL_TR[rol], "-",
                                     "Tarayıcı açılamadı", msg, oncelik="Düşük"))
                    break

    rapor_yaz(sonuc, klasor, args)
    print(f"\nBitti: {len(sonuc.sayfalar)} sayfa, {len(sonuc.bulgular)} bulgu.")
    print(f"Rapor : {os.path.join(klasor, 'rapor.html')}")
    print(f"Hatalar (Sheets'e yapıştır): {os.path.join(klasor, 'hatalar.csv')}")
    return 1 if any(b.oncelik == "Yüksek" for b in sonuc.bulgular) else 0


def main():
    p = argparse.ArgumentParser(description="ServiceDesk tüm site tarayıcı testi")
    p.add_argument("--url", "--adres", dest="adres", default="http://localhost:5220")
    p.add_argument("--browser", "--tarayici", dest="tarayici", nargs="+", default=["chromium", "firefox", "webkit", "msedge"],
                   choices=["chromium", "firefox", "webkit", "msedge"])
    p.add_argument("--role", "--rol", dest="rol", nargs="+", default=["User", "Agent", "Admin"], choices=list(ROLLER))
    p.add_argument("--max-pages", "--en-fazla", dest="en_fazla", type=int, default=120, help="rol başına en fazla sayfa")
    p.add_argument("--output", "--cikti", dest="cikti", default="results")
    p.add_argument("--mobile", "--mobil", dest="mobil", action="store_true", help="390×844 telefon ekranı")
    p.add_argument("--no-screenshots", "--ekransiz", dest="ekransiz", action="store_true", help="ekran görüntüsü alma")
    p.add_argument("--show", "--goster", dest="goster", action="store_true", help="tarayıcı penceresini göster")
    sys.exit(asyncio.run(ana(p.parse_args())))


if __name__ == "__main__":
    main()
