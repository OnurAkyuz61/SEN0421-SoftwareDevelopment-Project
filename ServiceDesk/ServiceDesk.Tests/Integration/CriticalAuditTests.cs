using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;
using ServiceDesk.Services;

namespace ServiceDesk.Tests.Integration;

// ───── KRİTİK ADMİN DENETİM KAYDI (SDS-271) ──────────────────────────────────
//
// AdminCriticalAudit.CriticalActions listesindeki işlemler yönetici ekranından
// yapılır ve her birinin:
//   • doğru AuditAction ile AuditLog'a düştüğü
//   • /Audit ekranındaki "yalnızca kritik" süzgeciyle listelendiği
//   • kaydın içeriğinin okunabilir olduğu (kim, hangi kayıt, eski → yeni)
// doğrulanır. Filtrelerin birlikte çalıştığı da ayrıca test edilir.
public class CriticalAuditTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _factory;

    public CriticalAuditTests(ServiceDeskFactory factory) => _factory = factory;

    private const string TokenSayfasi = "/Users";

    private List<AuditLog> Kayitlar(AuditAction eylem) =>
        _factory.Query(db => db.AuditLogs
            .AsNoTracking()
            .Where(a => a.Action == eylem)
            .OrderByDescending(a => a.Id)
            .ToList());

    // Denetim ekranındaki satırların "Olay" kolonundaki metinler
    private static List<string> EkrandakiOlaylar(string html)
    {
        var tbody = Regex.Match(html, "<tbody>(.*?)</tbody>", RegexOptions.Singleline);
        if (!tbody.Success) return new List<string>();

        return Regex.Matches(tbody.Groups[1].Value, "<tr>(.*?)</tr>", RegexOptions.Singleline)
            .Select(tr =>
            {
                var hucreler = Regex.Matches(tr.Groups[1].Value, "<td[^>]*>(.*?)</td>", RegexOptions.Singleline)
                    .Select(td => Regex.Replace(td.Groups[1].Value, "<[^>]*>", " ").Trim())
                    .ToList();
                return hucreler.Count > 1 ? hucreler[1] : "";
            })
            .Where(s => s.Length > 0)
            .ToList();
    }

    // Yeni hesap için şifre ZORUNLU (UsersController.Edit) ve telefon TEKİL
    // olmalı; her test kendi hesabını açtığı için ikisi de üretiliyor.
    private static int _telefonSayaci;

    private static string TekilTelefon() =>
        $"0532{Interlocked.Increment(ref _telefonSayaci) + 1000000:D7}";

    private const string GecerliSifre = "Denetim.2026!x";

    // Test için yeni bir kullanıcı açar (başka testlerin hesaplarına dokunmasın)
    private async Task<int> KullaniciOlusturAsync(TestBrowser admin, string etiket)
    {
        var eposta = $"denetim-{etiket}-{Guid.NewGuid():N}@test.local".ToLowerInvariant();

        var r = await admin.PostFormAsync("/Users/Edit", TokenSayfasi,
            ("Id", "0"),
            ("FirstName", "Denetim"),
            ("LastName", etiket),
            ("Email", eposta),
            ("PhoneNumber", TekilTelefon()),
            ("Password", GecerliSifre),
            ("ConfirmPassword", GecerliSifre),
            ("Role", nameof(UserRole.User)),
            ("IsActive", "true"));

        // Doğrulama hatasında form yeniden gösterilir (200). Hangi alanın
        // reddedildiğini görmek için hata metinleri mesaja konuyor.
        if (r.StatusCode != HttpStatusCode.Found)
        {
            var govde = await r.Content.ReadAsStringAsync();
            var hatalar = System.Text.RegularExpressions.Regex
                .Matches(govde, "<span[^>]*field-validation-error[^>]*>(.*?)</span>",
                    System.Text.RegularExpressions.RegexOptions.Singleline)
                .Select(m => System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, "<[^>]*>", " ").Trim())
                .Where(t => t.Length > 0)
                .ToList();
            Assert.Fail($"Kullanıcı oluşturulamadı ({(int)r.StatusCode}). "
                        + $"Doğrulama hataları: {(hatalar.Count == 0 ? "(bulunamadı)" : string.Join(" | ", hatalar))}");
        }

        return _factory.Query(db => db.Users.Where(u => u.Email == eposta).Select(u => u.Id).Single());
    }

    // Düzenleme POST'u: şifre boş bırakılır (değişmez), telefon korunur
    private async Task<HttpResponseMessage> KullaniciGuncelleAsync(
        TestBrowser admin, int id, string soyad, UserRole rol)
    {
        var mevcut = _factory.Query(db => db.Users
            .Where(u => u.Id == id)
            .Select(u => new { u.Email, u.PhoneNumber })
            .Single());

        return await admin.PostFormAsync("/Users/Edit", TokenSayfasi,
            ("Id", id.ToString()),
            ("FirstName", "Denetim"),
            ("LastName", soyad),
            ("Email", mevcut.Email),
            ("PhoneNumber", mevcut.PhoneNumber ?? TekilTelefon()),
            ("Role", rol.ToString()),
            ("IsActive", "true"));
    }

    // ───── 1. Kullanıcı pasifleştirme ───────────────────────────────────

    [Fact]
    public async Task Kullanici_pasiflestirme_kritik_denetim_kaydi_uretir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var kullaniciId = await KullaniciOlusturAsync(admin, "pasif");

        var onceki = Kayitlar(AuditAction.AdminUserDeactivated).Count;

        var r = await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", kullaniciId.ToString()),
            ("isActive", "false"));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var kayitlar = Kayitlar(AuditAction.AdminUserDeactivated);
        Assert.Equal(onceki + 1, kayitlar.Count);

        var kayit = kayitlar[0];
        Assert.True(AdminCriticalAudit.IsCritical(kayit.Action));

        // İçerik: işlemi yapan, etkilenen kayıt ve yeni değer okunabilir
        Assert.Equal(ServiceDeskFactory.Admin.Email, kayit.Email);          // kim yaptı
        Assert.Contains($"#{kullaniciId}", kayit.Detail!);                  // hangi kayıt
        Assert.Contains("Denetim pasif", kayit.Detail!);                    // kimin adı
        Assert.Contains("pasif", kayit.Detail!);                            // yeni değer

        // Kullanıcı gerçekten pasifleşti
        Assert.False(_factory.Query(db => db.Users.First(u => u.Id == kullaniciId).IsActive));
    }

    [Fact]
    public async Task Kullanici_aktiflestirme_de_kritik_kayit_uretir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var kullaniciId = await KullaniciOlusturAsync(admin, "aktif");

        await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", kullaniciId.ToString()), ("isActive", "false"));

        var onceki = Kayitlar(AuditAction.AdminUserActivated).Count;

        await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", kullaniciId.ToString()), ("isActive", "true"));

        var kayitlar = Kayitlar(AuditAction.AdminUserActivated);
        Assert.Equal(onceki + 1, kayitlar.Count);
        Assert.Contains("aktif", kayitlar[0].Detail!);
    }

    // ───── 2. Rol değişikliği ───────────────────────────────────────────

    [Fact]
    public async Task Rol_degisikligi_eski_ve_yeni_rolu_kayda_yazar()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var kullaniciId = await KullaniciOlusturAsync(admin, "rol");

        var onceki = Kayitlar(AuditAction.AdminUserRoleChanged).Count;

        // User → Agent
        var r = await KullaniciGuncelleAsync(admin, kullaniciId, "rol", UserRole.Agent);
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var kayitlar = Kayitlar(AuditAction.AdminUserRoleChanged);
        Assert.Equal(onceki + 1, kayitlar.Count);

        var kayit = kayitlar[0];
        Assert.True(AdminCriticalAudit.IsCritical(kayit.Action));
        Assert.Contains($"#{kullaniciId}", kayit.Detail!);

        // Eski → yeni rol birlikte, Türkçe etiketlerle
        Assert.Contains(Ui.RoleText(UserRole.User), kayit.Detail!);
        Assert.Contains(Ui.RoleText(UserRole.Agent), kayit.Detail!);
        Assert.Contains("→", kayit.Detail!);

        Assert.Equal(UserRole.Agent, _factory.Query(db => db.Users.First(u => u.Id == kullaniciId).Role));
    }

    [Fact]
    public async Task Rol_degismediyse_kayit_uretilmez()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var kullaniciId = await KullaniciOlusturAsync(admin, "ayni-rol");

        var onceki = Kayitlar(AuditAction.AdminUserRoleChanged).Count;

        // Aynı rolle kaydet: yalnızca soyad değişiyor
        var r = await KullaniciGuncelleAsync(admin, kullaniciId, "ayni-rol-yeni", UserRole.User);
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        Assert.Equal(onceki, Kayitlar(AuditAction.AdminUserRoleChanged).Count);
    }

    // ───── 3. Talep arşivleme ve geri yükleme ───────────────────────────

    [Fact]
    public async Task Talep_arsivleme_ve_geri_yukleme_kritik_kayit_uretir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        var ticketId = _factory.Query(db =>
        {
            var user = db.Users.First(u => u.Email == ServiceDeskFactory.User.Email);
            var t = new Ticket
            {
                Title = "Denetim arşiv testi",
                Description = "Arşivleme denetim kaydı",
                Type = TicketType.Incident,
                Priority = Priority.Low,
                CategoryId = 2,
                RequesterId = user.Id,
                RequesterName = user.FullName,
                Status = TicketStatus.New,
                ApprovalStatus = ApprovalStatus.NotRequired,
                CreatedAt = DateTime.UtcNow,
                SlaDueAt = DateTime.UtcNow.AddDays(1)
            };
            db.Tickets.Add(t);
            db.SaveChanges();
            t.Number = Ui.BuildTicketNumber(t);
            db.SaveChanges();
            return t.Id;
        });

        // SQLite rowversion üretmiyor (SQL Server'a özgü): bellekteki test
        // veritabanında RowVersion null kalır, eşzamanlılık belirteci boş
        // gönderilir. TicketConcurrency boş belirteci "kontrol edilemedi"
        // sayıp işleme izin verir.
        var rowVersion = _factory.Query(db =>
        {
            var rv = db.Tickets.AsNoTracking().First(t => t.Id == ticketId).RowVersion;
            return rv == null ? "" : Convert.ToBase64String(rv);
        });

        // ── Arşivle ──
        var oncekiArsiv = Kayitlar(AuditAction.TicketArchived).Count;

        var r = await admin.PostFormAsync("/Tickets/SoftDelete", "/Tickets",
            ("id", ticketId.ToString()),
            ("reason", "Yinelenen kayıt; demo için arşivlendi"),
            ("rowVersion", rowVersion));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var arsivKayitlari = Kayitlar(AuditAction.TicketArchived);
        Assert.Equal(oncekiArsiv + 1, arsivKayitlari.Count);

        var arsiv = arsivKayitlari[0];
        Assert.True(AdminCriticalAudit.IsCritical(arsiv.Action));
        Assert.Equal(ticketId, arsiv.TicketId);                 // etkilenen kayıt
        Assert.Contains("arşivlendi", arsiv.Detail!);
        Assert.Contains("Yinelenen kayıt", arsiv.Detail!);      // gerekçe kayda geçti

        // ── Geri yükle ──
        var oncekiGeri = Kayitlar(AuditAction.TicketRestored).Count;

        r = await admin.PostFormAsync("/Tickets/Restore", "/Tickets",
            ("id", ticketId.ToString()));
        Assert.Equal(HttpStatusCode.Found, r.StatusCode);

        var geriKayitlari = Kayitlar(AuditAction.TicketRestored);
        Assert.Equal(oncekiGeri + 1, geriKayitlari.Count);
        Assert.Equal(ticketId, geriKayitlari[0].TicketId);
        Assert.Contains("geri yüklendi", geriKayitlari[0].Detail!);
    }

    // ───── 4. criticalOnly süzgeci ──────────────────────────────────────

    [Fact]
    public async Task CriticalOnly_sadece_kritik_eylemleri_listeler()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);

        // Kritik olmayan bir kayıt üret: yalnızca alan değişikliği
        var kullaniciId = await KullaniciOlusturAsync(admin, "suzgec");

        await KullaniciGuncelleAsync(admin, kullaniciId, "suzgec-yeni", UserRole.User);

        // Kritik kayıt da üret
        await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", kullaniciId.ToString()), ("isActive", "false"));

        // Süzgeçsiz: kritik olmayan kayıtlar da var
        var hepsi = await admin.GetHtmlAsync("/Audit");
        var hepsiOlaylar = EkrandakiOlaylar(hepsi);
        Assert.NotEmpty(hepsiOlaylar);

        // Yalnızca kritik: listedeki her satır kritik eylemlerden biri
        var kritik = await admin.GetHtmlAsync("/Audit?criticalOnly=true");
        var kritikOlaylar = EkrandakiOlaylar(kritik);
        Assert.NotEmpty(kritikOlaylar);

        var kritikMetinler = AdminCriticalAudit.CriticalActions
            .Select(Ui.AuditActionText).ToHashSet();

        Assert.All(kritikOlaylar, o => Assert.Contains(o, kritikMetinler));

        // Kritik olmayan "Kullanıcı alanları değişti" süzgeçte görünmez
        var alanDegisti = Ui.AuditActionText(AuditAction.UserFieldsChanged);
        Assert.DoesNotContain(alanDegisti, kritikOlaylar);
        Assert.Contains(alanDegisti, hepsiOlaylar);
    }

    [Fact]
    public async Task Filtreler_birlikte_calisir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var kullaniciId = await KullaniciOlusturAsync(admin, "birlikte");

        await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", kullaniciId.ToString()), ("isActive", "false"));

        // action süzgeci: yalnızca pasifleştirme
        var eylem = nameof(AuditAction.AdminUserDeactivated);
        var sadeceEylem = await admin.GetHtmlAsync($"/Audit?action={eylem}");
        var olaylar = EkrandakiOlaylar(sadeceEylem);
        Assert.NotEmpty(olaylar);
        Assert.All(olaylar, o => Assert.Equal(Ui.AuditActionText(AuditAction.AdminUserDeactivated), o));

        // action + arama metni birlikte: ayrıntıda kullanıcı id'si geçen kayıt
        var birlikte = await admin.GetHtmlAsync($"/Audit?action={eylem}&q=%23{kullaniciId}");
        Assert.Contains($"#{kullaniciId}", birlikte);
        var birlikteOlaylar = EkrandakiOlaylar(birlikte);
        Assert.NotEmpty(birlikteOlaylar);
        Assert.All(birlikteOlaylar, o => Assert.Equal(Ui.AuditActionText(AuditAction.AdminUserDeactivated), o));

        // Eşleşmeyen arama: liste boş
        var bos = await admin.GetHtmlAsync($"/Audit?action={eylem}&q=hicbirseyebenzemeyenmetin");
        Assert.Empty(EkrandakiOlaylar(bos));

        // action verildiğinde criticalOnly yok sayılır (controller: else if),
        // ikisi birlikte verilse de action kazanır
        var ikisi = await admin.GetHtmlAsync($"/Audit?action={eylem}&criticalOnly=true");
        Assert.All(EkrandakiOlaylar(ikisi),
            o => Assert.Equal(Ui.AuditActionText(AuditAction.AdminUserDeactivated), o));
    }

    // ───── 5. Zaman ve yetki ────────────────────────────────────────────

    [Fact]
    public async Task Denetim_ekraninda_zaman_turkiye_saatiyle_gosterilir()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var kullaniciId = await KullaniciOlusturAsync(admin, "saat");

        await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", kullaniciId.ToString()), ("isActive", "false"));

        var kayit = Kayitlar(AuditAction.AdminUserDeactivated)[0];
        var beklenen = AppTime.ToLocal(kayit.CreatedAt).ToString("dd.MM.yyyy HH:mm:ss");

        var html = await admin.GetHtmlAsync($"/Audit?action={nameof(AuditAction.AdminUserDeactivated)}");

        Assert.Contains(beklenen, html);
    }

    // GERİLEME TESTİ — "action" parametresi route değeri tarafından gölgelenmesin.
    //
    // MVC varsayılan route'u {controller}/{action}/{id?} olduğu için "action"
    // aynı zamanda bir route değeridir ve model bağlama route değerlerini
    // sorgu dizesinden ÖNCE okur. AuditController.Index'teki parametre
    // [FromQuery] olmadan sorgudaki değeri değil route'tan gelen "Index"
    // metnini alıyordu; AuditAction'a çevrilemediği için null kalıyor ve
    // olay süzgeci sessizce hiç çalışmıyordu (ekranda bütün kayıtlar
    // görünüyordu). Bu test o hatayı yakalar.
    [Fact]
    public async Task Olay_suzgeci_route_degeri_tarafindan_golgelenmez()
    {
        using var admin = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Admin);
        var kullaniciId = await KullaniciOlusturAsync(admin, "golge");

        // Biri KRİTİK (pasifleştirme), biri kritik DEĞİL (alan değişikliği):
        // süzgeç çalışmazsa ikisi de listelenir
        await KullaniciGuncelleAsync(admin, kullaniciId, "golge-yeni", UserRole.User);
        await admin.PostFormAsync("/Users/SetActive", TokenSayfasi,
            ("id", kullaniciId.ToString()), ("isActive", "false"));

        var pasiflestirme = Ui.AuditActionText(AuditAction.AdminUserDeactivated);
        var alanDegisikligi = Ui.AuditActionText(AuditAction.UserFieldsChanged);

        // Süzgeçsiz ekranda iki olay türü de var
        var hepsi = EkrandakiOlaylar(await admin.GetHtmlAsync("/Audit"));
        Assert.Contains(pasiflestirme, hepsi);
        Assert.Contains(alanDegisikligi, hepsi);

        // action=AdminUserDeactivated: YALNIZCA pasifleştirme satırları
        var suzulmus = EkrandakiOlaylar(
            await admin.GetHtmlAsync($"/Audit?action={nameof(AuditAction.AdminUserDeactivated)}"));

        Assert.NotEmpty(suzulmus);
        Assert.All(suzulmus, o => Assert.Equal(pasiflestirme, o));
        Assert.DoesNotContain(alanDegisikligi, suzulmus);

        // Ve süzgeç gerçekten daralttı: süzülmüş liste süzgeçsizden küçük
        Assert.True(suzulmus.Count < hepsi.Count,
            "Olay süzgeci listeyi daraltmadı: parametre route değeriyle gölgelenmiş olabilir");

        // Seçim ekranda da korunuyor (yenileme sonrası kullanıcı ne süzdüğünü görür)
        var html = await admin.GetHtmlAsync($"/Audit?action={nameof(AuditAction.AdminUserDeactivated)}");
        Assert.Matches($"value=\"{nameof(AuditAction.AdminUserDeactivated)}\"[^>]*selected", html);
    }

    [Fact]
    public async Task Denetim_ekrani_yalnizca_yoneticiye_acik()
    {
        using var agent = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.Agent);
        var agentRes = await agent.Client.GetAsync("/Audit");
        Assert.NotEqual(HttpStatusCode.OK, agentRes.StatusCode);

        using var user = await TestBrowser.LoginAsync(_factory, ServiceDeskFactory.User);
        var userRes = await user.Client.GetAsync("/Audit");
        Assert.NotEqual(HttpStatusCode.OK, userRes.StatusCode);
    }
}
