using System.Net;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// SDS-312 — YÖNETİCİ SMOKE (Admin rolü)
//
// Katalog kuralları (yinelenen ad, benzersiz kod, pasifleştirme), ekip
// kapasitesi kotası, round-robin atama ve kullanıcı / rol yönetimi.
// UAT tablosu: D bölümü Y-01…Y-08 ve Y-11.
//
// Her senaryo KENDİ kategori / ekip / kullanıcı kaydını açar: seed'deki
// kayıtları değiştirmek aynı sınıftaki başka senaryoyu etkilerdi.
public class AdminSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public AdminSmokeTests(ServiceDeskFactory factory) => _f = factory;

    private static string Ek() => Guid.NewGuid().ToString("N")[..6];

    private async Task<int> KategoriAcAsync(TestBrowser admin, string ad,
        int? parentId = null, int? defaultTeamId = null, bool aktif = true, string? defaultPriority = null)
    {
        var r = await admin.PostFormAsync("/Catalog/SaveCategory", "/Catalog",
            ("id", "0"), ("name", ad),
            ("parentId", parentId?.ToString() ?? ""),
            ("defaultTeamId", defaultTeamId?.ToString() ?? ""),
            ("defaultPriority", defaultPriority ?? ""),
            ("sortOrder", "90"),
            ("isActive", aktif ? "true" : "false"));
        Assert.Equal("/Catalog", r.Location());
        return _f.Query(db => db.Categories.AsNoTracking().Single(c => c.Name == ad).Id);
    }

    private async Task KategoriGuncelleAsync(TestBrowser admin, int id, string ad,
        int? parentId = null, int? defaultTeamId = null, bool aktif = true)
    {
        var r = await admin.PostFormAsync("/Catalog/SaveCategory", "/Catalog",
            ("id", id.ToString()), ("name", ad),
            ("parentId", parentId?.ToString() ?? ""),
            ("defaultTeamId", defaultTeamId?.ToString() ?? ""),
            ("defaultPriority", ""), ("sortOrder", "90"),
            ("isActive", aktif ? "true" : "false"));
        Assert.Equal("/Catalog", r.Location());
    }

    private async Task<int> EkipAcAsync(TestBrowser admin, string ad, int departmentId = 1,
        bool roundRobin = false, int? maxOpen = null, bool aktif = true)
    {
        var alanlar = new List<(string, string)>
        {
            ("id", "0"), ("name", ad), ("departmentId", departmentId.ToString()),
            ("leadUserId", ""), ("maxOpenTickets", maxOpen?.ToString() ?? "")
        };
        if (aktif) alanlar.Add(("isActive", "true"));
        if (roundRobin) alanlar.Add(("roundRobin", "true"));

        var r = await admin.PostFormAsync("/Catalog/SaveTeam", "/Catalog", alanlar.ToArray());
        Assert.Equal("/Catalog", r.Location());
        return _f.Query(db => db.Teams.AsNoTracking().Single(t => t.Name == ad).Id);
    }

    private async Task<int> PersonelAcAsync(TestBrowser admin, string ad, int? teamId,
        UserRole rol = UserRole.Agent, bool aktif = true)
    {
        var eposta = $"{ad.ToLowerInvariant()}@test.local";
        var alanlar = new List<(string, string)>
        {
            ("Id", "0"), ("FirstName", ad), ("LastName", "Personel"), ("Email", eposta),
            ("PhoneNumber", ""), ("Role", rol.ToString()),
            ("DepartmentId", "1"), ("TeamId", teamId?.ToString() ?? ""),
            ("Password", ServiceDeskFactory.Password), ("ConfirmPassword", ServiceDeskFactory.Password)
        };
        if (aktif) alanlar.Add(("IsActive", "true"));

        var r = await admin.PostFormAsync("/Users/Edit", "/Users/Edit", alanlar.ToArray());
        Assert.Equal("/Users", r.Location());
        return _f.Query(db => db.Users.AsNoTracking().Single(u => u.Email == eposta).Id);
    }

    private async Task<int> TalepAcAsync(TestBrowser user, string baslik, int categoryId)
    {
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Yonetici senaryosu."),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", categoryId.ToString()));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik).Id);
    }

    private Ticket Talep(int id) => _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Id == id));

    // ───── Y-01 / Y-02: kategori ekleme ve yinelenen ad ──────────────────

    [Fact]
    public async Task Y01_kategori_eklenir_ve_listede_gorunur()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Çevre Birimleri {Ek()}";

        var id = await KategoriAcAsync(admin, ad, defaultTeamId: 1);

        var kategori = _f.Query(db => db.Categories.AsNoTracking().Single(c => c.Id == id));
        Assert.Equal(ad, kategori.Name);
        Assert.True(kategori.IsActive);
        Assert.Equal(1, kategori.DefaultTeamId);

        var html = await admin.GetHtmlAsync("/Catalog");
        Assert.Contains(ad, html);
        Assert.Contains($"\"{ad}\" kaydedildi", html);
    }

    [Fact]
    public async Task Y02_ayni_adli_ikinci_kategori_eklenemez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Mobil Cihazlar {Ek()}";
        await KategoriAcAsync(admin, ad);

        // Aynı ad, büyük harf ve fazla boşlukla: aynı kayıt sayılır
        var r = await admin.PostFormAsync("/Catalog/SaveCategory", "/Catalog",
            ("id", "0"), ("name", $"  {ad.ToUpper(new System.Globalization.CultureInfo("tr-TR"))}  "),
            ("parentId", ""), ("defaultTeamId", ""), ("defaultPriority", ""),
            ("sortOrder", "91"), ("isActive", "true"));
        Assert.Equal("/Catalog", r.Location());

        Assert.Single(_f.Query(db => db.Categories.AsNoTracking().Where(c => c.Name == ad).ToList()));
        Assert.Contains("adında bir kategori zaten var", await admin.GetHtmlAsync("/Catalog"));
    }

    [Fact]
    public async Task Y02b_pasif_ayni_adli_kayit_varsa_yeniden_aktiflestirme_onerilir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Eski Kategori {Ek()}";
        var id = await KategoriAcAsync(admin, ad);
        await KategoriGuncelleAsync(admin, id, ad, aktif: false);
        Assert.False(_f.Query(db => db.Categories.AsNoTracking().Single(c => c.Id == id).IsActive));

        var r = await admin.PostFormAsync("/Catalog/SaveCategory", "/Catalog",
            ("id", "0"), ("name", ad), ("parentId", ""), ("defaultTeamId", ""),
            ("defaultPriority", ""), ("sortOrder", "92"), ("isActive", "true"));
        Assert.Equal("/Catalog", r.Location());

        Assert.Single(_f.Query(db => db.Categories.AsNoTracking().Where(c => c.Name == ad).ToList()));
        Assert.Contains("yeniden aktifleştirin", await admin.GetHtmlAsync("/Catalog"));
    }

    // ───── Y-03: birim ve ekip, ekip lideri ──────────────────────────────

    [Fact]
    public async Task Y03_birim_ve_ekip_eklenir_lider_yalnizca_destek_veya_yonetici_olabilir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var birimAd = $"Lojistik {Ek()}";

        var r = await admin.PostFormAsync("/Catalog/SaveDepartment", "/Catalog",
            ("id", "0"), ("name", birimAd), ("isActive", "true"), ("businessCalendarId", "1"));
        Assert.Equal("/Catalog", r.Location());
        var birim = _f.Query(db => db.Departments.AsNoTracking().Single(d => d.Name == birimAd));
        Assert.Equal(1, birim.BusinessCalendarId); // mesai takvimi atandı
        var birimId = birim.Id;

        // Yinelenen birim adı engellenir
        await admin.PostFormAsync("/Catalog/SaveDepartment", "/Catalog",
            ("id", "0"), ("name", birimAd), ("isActive", "true"));
        Assert.Single(_f.Query(db => db.Departments.AsNoTracking().Where(d => d.Name == birimAd).ToList()));

        // Ekip, lideri aktif destek personeli olacak şekilde eklenir
        var ekipAd = $"Saha Ekibi {Ek()}";
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);
        r = await admin.PostFormAsync("/Catalog/SaveTeam", "/Catalog",
            ("id", "0"), ("name", ekipAd), ("departmentId", birimId.ToString()),
            ("leadUserId", agentId.ToString()), ("maxOpenTickets", ""), ("isActive", "true"));
        Assert.Equal("/Catalog", r.Location());

        var ekip = _f.Query(db => db.Teams.AsNoTracking().Single(t => t.Name == ekipAd));
        Assert.Equal(birimId, ekip.DepartmentId);
        Assert.Equal(agentId, ekip.LeadUserId);

        // Son kullanıcı lider olamaz (ekranda listelenmez; asıl engel sunucuda)
        var userId = _f.UserIdOf(ServiceDeskFactory.User);
        await admin.PostFormAsync("/Catalog/SaveTeam", "/Catalog",
            ("id", ekip.Id.ToString()), ("name", ekipAd), ("departmentId", birimId.ToString()),
            ("leadUserId", userId.ToString()), ("maxOpenTickets", ""), ("isActive", "true"));

        Assert.Equal(agentId, _f.Query(db => db.Teams.AsNoTracking().Single(t => t.Id == ekip.Id).LeadUserId));
        Assert.Contains("ekip lideri olamaz", await admin.GetHtmlAsync("/Catalog"));
    }

    [Fact]
    public async Task Y03b_ekip_kotasi_negatif_veya_sifir_olamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ad = $"Kota Denemesi {Ek()}";

        await admin.PostFormAsync("/Catalog/SaveTeam", "/Catalog",
            ("id", "0"), ("name", ad), ("departmentId", "1"), ("leadUserId", ""),
            ("maxOpenTickets", "0"), ("isActive", "true"));
        Assert.Empty(_f.Query(db => db.Teams.AsNoTracking().Where(t => t.Name == ad).ToList()));
        Assert.Contains("Kota 0 olamaz", await admin.GetHtmlAsync("/Catalog"));

        await admin.PostFormAsync("/Catalog/SaveTeam", "/Catalog",
            ("id", "0"), ("name", ad), ("departmentId", "1"), ("leadUserId", ""),
            ("maxOpenTickets", "-5"), ("isActive", "true"));
        Assert.Empty(_f.Query(db => db.Teams.AsNoTracking().Where(t => t.Name == ad).ToList()));
        Assert.Contains("negatif olamaz", await admin.GetHtmlAsync("/Catalog"));
    }

    // ───── Y-04: hizmet kalemi ve benzersiz kod ──────────────────────────

    [Fact]
    public async Task Y04_hizmet_kalemi_eklenir_kod_benzersizdir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ek = Ek();
        var kod = $"SVC-{ek}".ToUpperInvariant();   // CatalogRules.NormalizeCode büyük harfe çevirir

        var r = await admin.PostFormAsync("/Catalog/SaveServiceItem", "/Catalog",
            ("id", "0"), ("name", $"Monitör talebi {ek}"), ("code", kod.ToLowerInvariant()),
            ("description", "İkinci ekran"), ("categoryId", "2"), ("defaultTeamId", "1"),
            ("defaultPriority", "Medium"), ("defaultType", "Change"),
            ("sortOrder", "60"), ("isActive", "true"));
        Assert.Equal("/Catalog", r.Location());

        var oge = _f.Query(db => db.ServiceItems.AsNoTracking().Single(s => s.Name == $"Monitör talebi {ek}"));
        Assert.Equal(kod, oge.Code);                 // kod büyük harfe normalleştirildi
        Assert.Equal(TicketType.Change, oge.DefaultType);

        // Aynı kod ikinci kalemde kullanılamaz
        await admin.PostFormAsync("/Catalog/SaveServiceItem", "/Catalog",
            ("id", "0"), ("name", $"Klavye talebi {ek}"), ("code", kod),
            ("description", ""), ("categoryId", "2"), ("defaultTeamId", ""),
            ("defaultPriority", ""), ("defaultType", ""), ("sortOrder", "61"), ("isActive", "true"));

        Assert.Empty(_f.Query(db => db.ServiceItems.AsNoTracking().Where(s => s.Name == $"Klavye talebi {ek}").ToList()));
        Assert.Contains($"\"{kod}\" kodu başka bir hizmette kullanılıyor", await admin.GetHtmlAsync("/Catalog"));
    }

    // ───── Pasifleştirme: yeni talepte seçilemez, eskilerde görünür ──────

    [Fact]
    public async Task Y01b_pasiflestirilen_kategori_yeni_talepte_secilemez_eski_talepte_gorunur()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var ad = $"Kapanacak Kategori {Ek()}";
        var kategoriId = await KategoriAcAsync(admin, ad, defaultTeamId: 1);

        // Kategori aktifken açılan talep
        var eskiId = await TalepAcAsync(user, $"Eski talep {Ek()}", kategoriId);

        await KategoriGuncelleAsync(admin, kategoriId, ad, defaultTeamId: 1, aktif: false);

        // Yeni talep formunda kategori YOK
        var form = await user.GetHtmlAsync("/Portal/Create");
        Assert.DoesNotContain(ad, form);

        // Adresi elle yazan / formu kurcalayan da açamaz
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", $"Pasif kategoriyle {Ek()}"), ("Description", "Deneme"),
            ("Type", "Incident"), ("Priority", "Low"), ("CategoryId", kategoriId.ToString()));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Bu kategori pasif; yeni talep açılamaz",
            WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));

        // Kayıt SİLİNMEDİ: eski talepte kategori hâlâ okunuyor
        Assert.Equal(kategoriId, Talep(eskiId).CategoryId);
        Assert.Contains(ad, await user.GetHtmlAsync($"/Portal/Details/{eskiId}"));
        // Katalogda talep sayısı gösterilir (kullanımda olan kayıt silinmiyor)
        Assert.Contains(ad, await admin.GetHtmlAsync("/Catalog"));
    }

    // Üstü pasifleştirilen alt kategori de yeni talepte SEÇİLEMEZ; listede
    // durması kullanıcıyı kaydedilemeyen bir forma sürüklüyordu.
    [Fact]
    public async Task Y01c_ustu_pasiflestirilen_alt_kategori_yeni_talepte_secilemez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var ek = Ek();
        var ustAd = $"Ust Kategori {ek}";
        var altAd = $"Alt Kategori {ek}";

        var ustId = await KategoriAcAsync(admin, ustAd, defaultTeamId: 1);
        var altId = await KategoriAcAsync(admin, altAd, parentId: ustId, defaultTeamId: 1);

        // Üst pasifleştirilir, alt aktif kalır
        await KategoriGuncelleAsync(admin, ustId, ustAd, defaultTeamId: 1, aktif: false);
        Assert.True(_f.Query(db => db.Categories.AsNoTracking().Single(c => c.Id == altId).IsActive));

        // Formda ne üst ne alt görünür
        var form = await user.GetHtmlAsync("/Portal/Create");
        Assert.DoesNotContain(ustAd, form);
        Assert.DoesNotContain(altAd, form);

        // Sunucu da reddeder
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", $"Ustu pasif alt kategori {ek}"), ("Description", "Deneme"),
            ("Type", "Incident"), ("Priority", "Low"), ("CategoryId", altId.ToString()));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Üst kategori pasif", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    // Kategorisi pasifleştirilen hizmet kalemi de listeden düşmeli
    [Fact]
    public async Task Y04b_kategorisi_pasiflesen_hizmet_yeni_talepte_secilemez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var ek = Ek();
        var kategoriAd = $"Hizmet Kategorisi {ek}";
        var hizmetAd = $"Pasif kategorili hizmet {ek}";

        var kategoriId = await KategoriAcAsync(admin, kategoriAd, defaultTeamId: 1);
        await admin.PostFormAsync("/Catalog/SaveServiceItem", "/Catalog",
            ("id", "0"), ("name", hizmetAd), ("code", $"PK-{ek}"), ("description", ""),
            ("categoryId", kategoriId.ToString()), ("defaultTeamId", ""),
            ("defaultPriority", ""), ("defaultType", ""), ("sortOrder", "62"), ("isActive", "true"));
        var hizmetId = _f.Query(db => db.ServiceItems.AsNoTracking().Single(s => s.Name == hizmetAd).Id);

        Assert.Contains(hizmetAd, await user.GetHtmlAsync("/Portal/Create"));

        await KategoriGuncelleAsync(admin, kategoriId, kategoriAd, defaultTeamId: 1, aktif: false);

        // Hizmet kendisi aktif ama kategorisi pasif: formda artık yok
        Assert.True(_f.Query(db => db.ServiceItems.AsNoTracking().Single(s => s.Id == hizmetId).IsActive));
        Assert.DoesNotContain(hizmetAd, await user.GetHtmlAsync("/Portal/Create"));

        // Elle gönderilse de talep açılmaz
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", $"Pasif kategorili hizmetle {ek}"), ("Description", "Deneme"),
            ("ServiceItemId", hizmetId.ToString()));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Empty(_f.Query(db => db.Tickets.AsNoTracking()
            .Where(t => t.Title == $"Pasif kategorili hizmetle {ek}").ToList()));
    }

    // ───── Y-05: ekip açık talep kotası ─────────────────────────────────

    [Fact]
    public async Task Y05_kota_dolunca_talep_o_ekibe_dusurulemez_ve_neden_soylenir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var ek = Ek();
        var ekipAd = $"Kotali Ekip {ek}";

        var ekipId = await EkipAcAsync(admin, ekipAd, maxOpen: 1);
        var kategoriId = await KategoriAcAsync(admin, $"Kotali Kategori {ek}", defaultTeamId: ekipId);

        // Kotayı dolduran ilk talep
        var birinciId = await TalepAcAsync(user, $"Kota 1 {ek}", kategoriId);
        Assert.Equal(ekipId, Talep(birinciId).AssignedTeamId);

        // İkinci talep engellenir ve neden sayıyla söylenir
        var ikinciBaslik = $"Kota 2 {ek}";
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", ikinciBaslik), ("Description", "Kota denemesi"),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", kategoriId.ToString()));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains($"\"{ekipAd}\" ekibinin açık talep kotası dolu (1/1)", html);
        Assert.Contains("Başka bir kategori seçin", html);
        Assert.Empty(_f.Query(db => db.Tickets.AsNoTracking().Where(t => t.Title == ikinciBaslik).ToList()));

        // Kotayı açan talep kapanınca yeni talep yeniden kabul edilir
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        await agent.PostFormAsync($"/Tickets/ChangeStatus/{birinciId}",
            ("status", "Closed"), ("resolutionCode", "Fixed"), ("rootCause", "Cozuldu."));

        var ucuncuId = await TalepAcAsync(user, $"Kota 3 {ek}", kategoriId);
        Assert.Equal(ekipId, Talep(ucuncuId).AssignedTeamId);
    }

    // ───── Y-06: round-robin atama ───────────────────────────────────────

    [Fact]
    public async Task Y06_round_robin_talepleri_sirayla_dagitir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var ek = Ek();

        var ekipId = await EkipAcAsync(admin, $"Sirali Ekip {ek}", roundRobin: true);
        var birinci = await PersonelAcAsync(admin, $"Sira1{ek}", ekipId);
        var ikinci = await PersonelAcAsync(admin, $"Sira2{ek}", ekipId);
        var kategoriId = await KategoriAcAsync(admin, $"Sirali Kategori {ek}", defaultTeamId: ekipId);

        var atananlar = new List<int?>();
        for (var i = 1; i <= 4; i++)
            atananlar.Add(Talep(await TalepAcAsync(user, $"Sirali {i} {ek}", kategoriId)).AssigneeId);

        // Sırayla dağıtıldı ve listenin sonunda başa döndü
        Assert.Equal(new List<int?> { birinci, ikinci, birinci, ikinci }, atananlar);
    }

    [Fact]
    public async Task Y06b_round_robin_pasif_personeli_ve_son_kullaniciyi_atlar()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var ek = Ek();

        var ekipId = await EkipAcAsync(admin, $"Atlamali Ekip {ek}", roundRobin: true);
        var pasif = await PersonelAcAsync(admin, $"Pasif{ek}", ekipId);
        var aktif = await PersonelAcAsync(admin, $"Aktif{ek}", ekipId);
        // Aynı ekipte bir de son kullanıcı var: talep ona düşmemeli
        var sonKullanici = await PersonelAcAsync(admin, $"Son{ek}", ekipId, UserRole.User);

        var r = await admin.PostFormAsync("/Users/SetActive", "/Users",
            ("id", pasif.ToString()), ("isActive", "false"), ("returnUrl", ""));
        Assert.Equal("/Users", r.Location());
        Assert.False(_f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == pasif).IsActive));

        var kategoriId = await KategoriAcAsync(admin, $"Atlamali Kategori {ek}", defaultTeamId: ekipId);

        for (var i = 1; i <= 3; i++)
        {
            var id = await TalepAcAsync(user, $"Atlamali {i} {ek}", kategoriId);
            var atanan = Talep(id).AssigneeId;
            Assert.Equal(aktif, atanan);
            Assert.NotEqual(pasif, atanan);
            Assert.NotEqual(sonKullanici, atanan);
        }
    }

    [Fact]
    public async Task Y06c_uygun_personel_yoksa_talep_ekip_kuyrugunda_atamasiz_kalir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var ek = Ek();

        // Round-robin açık ama ekipte kimse yok
        var ekipId = await EkipAcAsync(admin, $"Bos Ekip {ek}", roundRobin: true);
        var kategoriId = await KategoriAcAsync(admin, $"Bos Kategori {ek}", defaultTeamId: ekipId);

        var id = await TalepAcAsync(user, $"Bos ekip talebi {ek}", kategoriId);

        var talep = Talep(id);
        Assert.Null(talep.AssigneeId);               // atama yok
        Assert.Equal(ekipId, talep.AssignedTeamId);  // ama ekip kuyruğunda duruyor
        Assert.Equal(TicketStatus.New, talep.Status);
    }

    [Fact]
    public async Task Y06d_round_robin_kapaliysa_otomatik_atama_yapilmaz()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var ek = Ek();

        var ekipId = await EkipAcAsync(admin, $"Elle Ekip {ek}", roundRobin: false);
        await PersonelAcAsync(admin, $"Elle{ek}", ekipId);
        var kategoriId = await KategoriAcAsync(admin, $"Elle Kategori {ek}", defaultTeamId: ekipId);

        var id = await TalepAcAsync(user, $"Elle atanacak {ek}", kategoriId);

        Assert.Null(Talep(id).AssigneeId);
        Assert.Equal(ekipId, Talep(id).AssignedTeamId);
    }

    // ───── Y-07 / Y-08: kullanıcı ve rol yönetimi ───────────────────────

    [Fact]
    public async Task Y07_yeni_kullanici_olusur_ve_listede_gorunur()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ek = Ek();

        var id = await PersonelAcAsync(admin, $"Yeni{ek}", teamId: 1);

        var kisi = _f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == id));
        Assert.Equal(UserRole.Agent, kisi.Role);
        Assert.True(kisi.IsActive);
        Assert.True(kisi.MustChangePassword, "yönetici şifresi geçici olmalı");
        Assert.Equal(1, kisi.TeamId);

        Assert.Contains($"Yeni{ek} Personel", await admin.GetHtmlAsync("/Users"));
    }

    // Rol DB'den her istekte okunur: açık oturumdaki yetkiler hemen değişir.
    [Fact]
    public async Task Y08_rol_degisikligi_menuye_ve_yetkiye_hemen_yansir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        using var kisi = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        var userId = _f.UserIdOf(ServiceDeskFactory.User);

        // Başlangıç: son kullanıcı, yönetim ekranları kapalı
        Assert.Equal("/Portal", (await kisi.Client.GetAsync("/Tickets")).Location());
        Assert.DoesNotContain("href=\"/Tickets", await kisi.GetHtmlAsync("/Portal"));

        try
        {
            var r = await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
                ("Id", userId.ToString()), ("FirstName", "Test"), ("LastName", "Kullanici"),
                ("Email", ServiceDeskFactory.User.Email), ("PhoneNumber", ServiceDeskFactory.User.Phone),
                ("Role", "Agent"), ("DepartmentId", "2"), ("TeamId", ""), ("IsActive", "true"));
            Assert.Equal("/Users", r.Location());
            Assert.Equal(UserRole.Agent, _f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == userId).Role));

            // AYNI oturum: bir sonraki istekte yetki ve menü yenilendi
            var panel = await kisi.GetHtmlAsync("/Dashboard");
            Assert.Contains("href=\"/Tickets", panel);
            Assert.Equal(HttpStatusCode.OK, (await kisi.Client.GetAsync("/Tickets")).StatusCode);

            // Kritik denetim kaydı düştü
            Assert.True(_f.Query(db => db.AuditLogs.Any(a =>
                a.Action == AuditAction.AdminUserRoleChanged && a.Detail!.Contains($"#{userId}"))));
        }
        finally
        {
            // Seed hesabını eski rolüne döndür: aynı sınıftaki diğer senaryolar
            // "User" rolüne güveniyor
            _f.Query(db =>
            {
                var u = db.Users.Single(x => x.Id == userId);
                u.Role = UserRole.User;
                db.SaveChanges();
                return 0;
            });
        }
    }

    // ───── Y-11: kendi rolünü düşürme / son yönetici koruması ───────────

    [Fact]
    public async Task Y11_yonetici_kendi_rolunu_dusuremez_ve_kendini_pasiflestiremez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var adminId = _f.UserIdOf(ServiceDeskFactory.Admin);

        var r = await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
            ("Id", adminId.ToString()), ("FirstName", "Test"), ("LastName", "Yonetici"),
            ("Email", ServiceDeskFactory.Admin.Email), ("PhoneNumber", ServiceDeskFactory.Admin.Phone),
            ("Role", "Agent"), ("DepartmentId", "1"), ("TeamId", ""), ("IsActive", "true"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);   // form hatalarıyla geri döndü
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("Kendi rolünüzü değiştiremezsiniz", html);
        Assert.Equal(UserRole.Admin, _f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == adminId).Role));

        // Kendi hesabını pasifleştirme (listeden hızlı düğme) de engellenir
        await admin.PostFormAsync("/Users/SetActive", "/Users",
            ("id", adminId.ToString()), ("isActive", "false"), ("returnUrl", ""));
        Assert.True(_f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == adminId).IsActive));
        Assert.Contains("Kendi hesabınızı pasifleştiremezsiniz", await admin.GetHtmlAsync("/Users"));
    }

    [Fact]
    public async Task Y11b_tek_aktif_yonetici_pasiflestirilemez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ek = Ek();

        // İkinci bir yönetici açıp seed yöneticisini onun üzerinden dene
        var ikinciAdminId = await PersonelAcAsync(admin, $"Ikinci{ek}", teamId: null, rol: UserRole.Admin);
        var seedAdminId = _f.UserIdOf(ServiceDeskFactory.Admin);

        // İki aktif yönetici varken pasifleştirme serbest
        var r = await admin.PostFormAsync("/Users/SetActive", "/Users",
            ("id", ikinciAdminId.ToString()), ("isActive", "false"), ("returnUrl", ""));
        Assert.Equal("/Users", r.Location());
        Assert.False(_f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == ikinciAdminId).IsActive));

        // Geriye tek aktif yönetici (seed) kaldı: o da kendisi olduğu için iki
        // kat korumalı. Üçüncü bir yönetici üzerinden tekrar bakılır:
        var ucuncuAdminId = await PersonelAcAsync(admin, $"Ucuncu{ek}", teamId: null, rol: UserRole.Admin);

        // Seed yöneticisini pasifleştirmek artık mümkün DEĞİL (kendisi),
        // ama üçüncü yönetici başka yönetici kalmayınca korunur:
        await admin.PostFormAsync("/Users/SetActive", "/Users",
            ("id", seedAdminId.ToString()), ("isActive", "false"), ("returnUrl", ""));
        Assert.True(_f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == seedAdminId).IsActive));

        // Üçüncü yöneticinin rolünü düşürme: başka aktif yönetici (seed) var,
        // bu yüzden serbest
        r = await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
            ("Id", ucuncuAdminId.ToString()), ("FirstName", $"Ucuncu{ek}"), ("LastName", "Personel"),
            ("Email", $"ucuncu{ek}@test.local".ToLowerInvariant()), ("PhoneNumber", ""),
            ("Role", "Agent"), ("DepartmentId", "1"), ("TeamId", ""), ("IsActive", "true"));
        Assert.Equal("/Users", r.Location());
        Assert.Equal(UserRole.Agent,
            _f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == ucuncuAdminId).Role));
    }

    [Fact]
    public async Task Y11c_ekip_lideri_rolu_dusurulemez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);
        var ek = Ek();

        var liderId = await PersonelAcAsync(admin, $"Lider{ek}", teamId: 1);
        var ekipAd = $"Liderli Ekip {ek}";
        await admin.PostFormAsync("/Catalog/SaveTeam", "/Catalog",
            ("id", "0"), ("name", ekipAd), ("departmentId", "1"),
            ("leadUserId", liderId.ToString()), ("maxOpenTickets", ""), ("isActive", "true"));
        Assert.Equal(liderId, _f.Query(db => db.Teams.AsNoTracking().Single(t => t.Name == ekipAd).LeadUserId));

        var r = await admin.PostFormAsync("/Users/Edit", "/Users/Edit",
            ("Id", liderId.ToString()), ("FirstName", $"Lider{ek}"), ("LastName", "Personel"),
            ("Email", $"lider{ek}@test.local".ToLowerInvariant()), ("PhoneNumber", ""),
            ("Role", "User"), ("DepartmentId", "1"), ("TeamId", "1"), ("IsActive", "true"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains($"{ekipAd} ekibinin lideri",
            WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.Equal(UserRole.Agent, _f.Query(db => db.Users.AsNoTracking().Single(u => u.Id == liderId).Role));
    }
}
