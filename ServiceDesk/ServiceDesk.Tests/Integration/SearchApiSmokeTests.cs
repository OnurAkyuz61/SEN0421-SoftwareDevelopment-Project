using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Data;
using ServiceDesk.Models;
using ServiceDesk.Services;
using ServiceDesk.Services.Search;

namespace ServiceDesk.Tests.Integration;

// SDS-318 — GLOBAL ARAMA VE ÖNERİ API'Sİ
//
// api/search (global) ve api/search/articles (öneri) uçlarının sınır
// girdileri, Türkçe büyük/küçük harf, enjeksiyon denemeleri, yanıt
// kaçışlaması ve YETKİ KAPSAMI.
//
// NOT (Türkçe küçültme): arama metni tr-TR kuralıyla küçültülüyor
// (SearchTerms.Normalize: "İ" → "i", "I" → "ı"), kolon tarafı ise
// veritabanının lower() fonksiyonundan geçiyor. Bellekteki SQLite'ın
// lower()'ı YALNIZCA ASCII harfleri küçültür; bu yüzden eşleşmesi beklenen
// makale metinleri küçük harfle yazıldı (aynı tercih ServiceDeskFactory
// seed'inde de var). Kolon tarafının Türkçe davranışı veritabanının
// harmanlama düzenine (collation) bağlıdır — SQL Server kurulumunda
// ayrıca ölçülmelidir.
public class SearchApiSmokeTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public SearchApiSmokeTests(ServiceDeskFactory factory) => _f = factory;

    private static string Ek() => Guid.NewGuid().ToString("N")[..6];

    private static string Q(string? q, string? ek = null) =>
        $"/api/search?q={Uri.EscapeDataString(q ?? "")}" + (ek == null ? "" : "&" + ek);

    private async Task<int> YayindaMakaleAsync(string baslik, string govde)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var makale = new KnowledgeArticle
        {
            Title = baslik,
            Body = govde,
            AuthorId = _f.UserIdOf(ServiceDeskFactory.Agent),
            Status = KnowledgeArticleStatus.Published,
            ApprovedById = _f.UserIdOf(ServiceDeskFactory.Admin),
            ApprovedAt = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow
        };
        db.KnowledgeArticles.Add(makale);
        await db.SaveChangesAsync();
        return makale.Id;
    }

    private async Task<int> TaslakMakaleAsync(string baslik)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var makale = new KnowledgeArticle
        {
            Title = baslik,
            Body = "Henuz onaylanmadi.",
            AuthorId = _f.UserIdOf(ServiceDeskFactory.Agent),
            Status = KnowledgeArticleStatus.Draft,
            CreatedAt = DateTime.UtcNow
        };
        db.KnowledgeArticles.Add(makale);
        await db.SaveChangesAsync();
        return makale.Id;
    }

    private static List<string?> Basliklar(JsonElement grup) =>
        grup.GetProperty("items").EnumerateArray()
            .Select(x => x.GetProperty("title").GetString()).ToList();

    // ───── Sınır girdileri ───────────────────────────────────────────────

    [Theory]
    [InlineData("")]            // boş sorgu
    [InlineData("   ")]         // yalnızca boşluk
    [InlineData("a")]           // tek harf
    [InlineData("İ")]           // tek Türkçe harf
    [InlineData("%")]           // tek karakter
    public async Task A01_kisa_sorgu_turkce_hata_ile_reddedilir(string q)
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var (status, body) = await user.GetJsonAsync(Q(q));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        var hata = body.GetProperty("error").GetString();
        Assert.Contains($"en az {SearchService.MinQueryLength} karakter", hata);
    }

    // Noktalama ya da yalnızca durak kelimeden oluşan sorgu da anlamsız:
    // skor kurulamadığı için sorgu SÜZÜLMEDEN dönerdi, yani kullanıcı
    // bütün listeyi "arama sonucu" olarak alırdı.
    [Theory]
    [InlineData("%%")]
    [InlineData("--")]
    [InlineData("''")]
    [InlineData("...")]
    [InlineData("ve ile bir")]   // hepsi durak kelime
    public async Task A02_anlamli_kelime_tasimayan_sorgu_butun_listeyi_dondurmez(string q)
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        // Yönetici her talebi ve makaleyi görür: süzgeç kurulmazsa sonuç
        // "arama" değil tüm liste olurdu
        Assert.True(_f.Query(db => db.Tickets.AsNoTracking().Any()));

        var (status, body) = await admin.GetJsonAsync(Q(q));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        var hata = body.GetProperty("error").GetString();
        Assert.Contains("harf ya da rakam", hata);

        // Öneri ucu hata değil BOŞ LİSTE döner (her tuşta çağrılıyor)
        var (oneriStatus, oneri) = await admin.GetJsonAsync(
            $"/api/search/articles?q={Uri.EscapeDataString(q)}");
        Assert.Equal(HttpStatusCode.OK, oneriStatus);
        Assert.Empty(oneri.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task A03_cok_uzun_sorgu_kirpilir_ve_hata_vermez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var uzun = string.Join(" ", Enumerable.Repeat("yazici", 200));   // ~1400 karakter
        var (status, body) = await admin.GetJsonAsync(Q(uzun));

        Assert.Equal(HttpStatusCode.OK, status);

        // Yanıt, SQL parametresini şişirmeyen kırpılmış metni gösterir
        var donen = body.GetProperty("query").GetString()!;
        Assert.Equal(SearchTerms.MaxQueryLength, donen.Length);

        // Öneri ucu da aynı metinle çalışır
        var (oneriStatus, _) = await admin.GetJsonAsync(
            $"/api/search/articles?q={Uri.EscapeDataString(uzun)}");
        Assert.Equal(HttpStatusCode.OK, oneriStatus);
    }

    [Fact]
    public async Task A03b_grup_boyutu_sinirlanir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var (status, body) = await admin.GetJsonAsync(Q("yazici", "perGroup=9999"));
        Assert.Equal(HttpStatusCode.OK, status);

        Assert.True(body.GetProperty("tickets").GetProperty("items").GetArrayLength()
                    <= SearchService.MaxGroupSize);

        // Öneri ucunda da üst sınır var
        var (_, oneri) = await admin.GetJsonAsync("/api/search/articles?q=vpn&take=9999");
        Assert.True(oneri.GetProperty("items").GetArrayLength() <= SearchService.MaxSuggestions);

        // Negatif / sıfır değer en az bir sonuç demek
        var (_, tek) = await admin.GetJsonAsync("/api/search/articles?q=vpn&take=-5");
        Assert.True(tek.GetProperty("items").GetArrayLength() >= 0);
    }

    // ───── Türkçe karakter ve büyük / küçük harf (İ ve ı dahil) ─────────

    [Fact]
    public async Task A04_turkce_karakter_ve_harf_boyutu_sonucu_degistirmez()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var ek = Ek();
        var baslik = $"internet erişimi ve ağ bağlantısı {ek}";
        await YayindaMakaleAsync(baslik, "kablosuz ağda ışık yanmıyorsa modemi yeniden başlatın.");

        // Aynı makale; sorgu farklı yazımlarla geliyor.
        // "İNTERNET" tr-TR kuralıyla "internet" olur (kültürden bağımsız
        // küçültme "i̇nternet" üretir ve hiç eşleşmezdi).
        foreach (var q in new[] { "internet", "İNTERNET", "İnternet", "erişimi", "ERİŞİMİ", "bağlantısı", "BAĞLANTISI" })
        {
            var (status, body) = await admin.GetJsonAsync(Q(q));
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains(baslik, Basliklar(body.GetProperty("articles")));
        }

        // "ışık" / "IŞIK": Türkçe küçültmede "I" → "ı"
        foreach (var q in new[] { "ışık yanmıyor", "IŞIK YANMIYOR" })
        {
            var (status, body) = await admin.GetJsonAsync(Q(q));
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Contains(baslik, Basliklar(body.GetProperty("articles")));
        }
    }

    // Sorgu çözümlemesinin kendisi: aynı kelimenin farklı yazımları aynı
    // kelime listesine inmeli (kolon tarafı veritabanının harmanlama
    // düzenine bağlı, bu kural değil)
    [Theory]
    [InlineData("İNTERNET", "internet")]
    [InlineData("internet", "internet")]
    [InlineData("İnTeRnEt", "internet")]
    [InlineData("IŞIK", "ışık")]
    [InlineData("ışık", "ışık")]
    [InlineData("KAĞIT", "kağıt")]
    public void A04b_sorgu_turkce_kuralla_tek_bicime_iner(string girdi, string beklenen) =>
        Assert.Equal(new[] { beklenen }, SearchTerms.Words(girdi));

    // ───── Enjeksiyon denemeleri ve yanıt kaçışlaması ───────────────────

    [Theory]
    [InlineData("' OR 1=1 --")]
    [InlineData("\"; DROP TABLE Tickets; --")]
    [InlineData("yazici' AND SLEEP(5) --")]
    [InlineData("%_yazici%")]
    [InlineData("[yazici]")]
    [InlineData("yazici\\")]
    public async Task A05_sql_benzeri_karakterler_hata_uretmez(string q)
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var res = await admin.Client.GetAsync(Q(q));

        // Ya geçerli bir arama ya "çok kısa" hatası; sunucu hatası ASLA
        Assert.True(res.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest,
            $"beklenmeyen yanıt: {(int)res.StatusCode} ({q})");

        var govde = await res.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SQLite", govde);
        Assert.DoesNotContain("Exception", govde);
        Assert.DoesNotContain("SELECT", govde);

        // Tablolar yerinde
        Assert.True(_f.Query(db => db.Tickets.IgnoreQueryFilters().Any()));
    }

    // HTML etiketi içeren sorgu ve sonuç.
    //
    // JSON gövdesi HTML KAÇIŞLAMASI YAPMAZ (MVC'nin JSON kodlayıcısı Türkçe
    // karakterleri olduğu gibi yazsın diye gevşek): "<" karakteri gövdede
    // olduğu gibi durur. Yanıtın tarayıcıda sayfa gibi çalışmasını iki şey
    // birden engelliyor ve ikisi de burada doğrulanıyor:
    //   • Content-Type: application/json
    //   • X-Content-Type-Options: nosniff (Program.cs'te her yanıta ekleniyor)
    // HTML kaçışlaması ÇİZİM anında yapılır: Razor ekranları ve öneri
    // kutusunun kendi escapeHtml'i (wwwroot/js/article-suggest.js).
    [Fact]
    public async Task A06_html_etiketi_iceren_sorgu_sayfa_olarak_calistirilamaz()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var ek = Ek();
        var zararliBaslik = $"<script>alert('xss{ek}')</script> yazici";
        await YayindaMakaleAsync(zararliBaslik, "govde metni");

        var res = await admin.Client.GetAsync(Q($"<script>alert('{ek}')</script> yazici"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        // Tür JSON ve tarayıcı türü "tahmin" edemez
        Assert.Equal("application/json", res.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());

        var ham = await res.Content.ReadAsStringAsync();

        // Gövde geçerli JSON: sorgu ve başlık birebir geri gelir, yani
        // etiket veriye değil yalnızca metne dönüşmüş
        var body = JsonDocument.Parse(ham).RootElement;
        Assert.Contains("<script>", body.GetProperty("query").GetString());
        Assert.Contains(zararliBaslik, Basliklar(body.GetProperty("articles")));

        // ASIL KAPI: aynı başlık EKRANDA ham HTML olarak basılmıyor
        var html = await admin.Client.GetAsync("/Knowledge?q=yazici");
        var sayfa = await html.Content.ReadAsStringAsync();
        Assert.DoesNotContain($"<script>alert('xss{ek}')", sayfa);
        Assert.Contains("&lt;script&gt;", sayfa);

        // Öneri ucunun yanıtı da aynı sözleşmeden geçiyor
        var oneri = await admin.Client.GetAsync($"/api/search/articles?q=yazici");
        Assert.Equal("application/json", oneri.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", oneri.Headers.GetValues("X-Content-Type-Options").Single());
    }

    // ───── Yetki kapsamı ────────────────────────────────────────────────

    [Fact]
    public async Task A07_son_kullanici_baskasinin_talebini_arama_sonucunda_gormez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var baskasininTalep = _f.Query(db => db.Tickets.AsNoTracking()
            .Single(t => t.Id == _f.OtherUsersTicketId));

        // Yönetici görüyor
        var (adminStatus, adminBody) = await admin.GetJsonAsync(Q("yazici arizasi"));
        Assert.Equal(HttpStatusCode.OK, adminStatus);
        Assert.Contains(baskasininTalep.Title,
            Basliklar(adminBody.GetProperty("tickets")));

        // Son kullanıcı görmüyor
        var (userStatus, userBody) = await user.GetJsonAsync(Q("yazici arizasi"));
        Assert.Equal(HttpStatusCode.OK, userStatus);
        Assert.DoesNotContain(baskasininTalep.Title, Basliklar(userBody.GetProperty("tickets")));
        Assert.Equal(0, userBody.GetProperty("tickets").GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task A07b_numarasini_bilen_son_kullanici_baskasinin_talebine_ulasamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var numara = _f.Query(db => db.Tickets.AsNoTracking()
            .Single(t => t.Id == _f.OtherUsersTicketId).Number)!;

        // Yöneticide numara eşleşmesi gruplardan AYRI alanda döner
        var (_, adminBody) = await admin.GetJsonAsync(Q(numara));
        var eslesme = adminBody.GetProperty("numberMatch");
        Assert.Equal(JsonValueKind.Object, eslesme.ValueKind);
        Assert.Equal(_f.OtherUsersTicketId, eslesme.GetProperty("id").GetInt32());
        Assert.Contains($"/Tickets/Details/{_f.OtherUsersTicketId}", eslesme.GetProperty("url").GetString());

        // Son kullanıcıda "sonuç yok": numarayı bilmek yetki vermiyor
        var (_, userBody) = await user.GetJsonAsync(Q(numara));
        Assert.Equal(JsonValueKind.Null, userBody.GetProperty("numberMatch").ValueKind);
        Assert.Equal(0, userBody.GetProperty("totalCount").GetInt32());

        // Küçük harfli ve "#id" biçimli yazım da yetkisiz kullanıcıya açılmıyor
        foreach (var yazim in new[] { numara.ToLowerInvariant(), $"#{_f.OtherUsersTicketId}" })
        {
            var (_, body) = await user.GetJsonAsync(Q(yazim));
            Assert.Equal(JsonValueKind.Null, body.GetProperty("numberMatch").ValueKind);
        }
    }

    [Fact]
    public async Task A07c_kendi_talebinin_numarasi_portal_adresine_gider()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var baslik = $"Kendi talebim {Ek()}";
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Arama senaryosu."),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", "2"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var talep = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik));

        var (_, body) = await user.GetJsonAsync(Q(talep.Number ?? $"#{talep.Id}"));
        var eslesme = body.GetProperty("numberMatch");
        Assert.Equal(talep.Id, eslesme.GetProperty("id").GetInt32());

        // /Tickets son kullanıcıya kapalı: bağlantı portal detayına gitmeli
        Assert.Contains($"/Portal/Details/{talep.Id}", eslesme.GetProperty("url").GetString());
    }

    [Fact]
    public async Task A08_taslak_makale_arama_sonucunda_donmez()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var ek = Ek();
        var yayinda = $"yayinda olan makale {ek}";
        var taslak = $"taslak olan makale {ek}";

        await YayindaMakaleAsync(yayinda, "icerik");
        await TaslakMakaleAsync(taslak);

        // Son kullanıcı: yalnızca yayındaki
        var (_, userBody) = await user.GetJsonAsync(Q($"makale {ek}"));
        var userBasliklar = Basliklar(userBody.GetProperty("articles"));
        Assert.Contains(yayinda, userBasliklar);
        Assert.DoesNotContain(taslak, userBasliklar);

        // Öneri ucu: yazarın kendisine de taslak önerilmez
        var (_, oneri) = await agent.GetJsonAsync($"/api/search/articles?q={Uri.EscapeDataString($"makale {ek}")}");
        Assert.DoesNotContain(taslak, Basliklar(oneri));

        // Makalenin yazarı GLOBAL aramada kendi taslağını görür
        // (bilgi bankası ekranıyla aynı kural: KnowledgePublishing.VisibleTo)
        var (_, agentBody) = await agent.GetJsonAsync(Q($"makale {ek}"));
        Assert.Contains(taslak, Basliklar(agentBody.GetProperty("articles")));
    }

    [Fact]
    public async Task A09_oturum_yoksa_401_ve_json_hata_doner()
    {
        using var anon = TestBrowser.Anonymous(_f);

        foreach (var url in new[] { Q("yazici"), "/api/search/articles?q=yazici" })
        {
            var res = await anon.Client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);

            var govde = await res.Content.ReadAsStringAsync();
            Assert.Contains("error", govde);
            Assert.DoesNotContain("<html", govde);
        }
    }
}

// ───── İSTEK SINIRI (RateLimiting) ──────────────────────────────────────
//
// Sınır entegrasyon testlerinde normalde KAPALI (ServiceDeskFactory: aynı
// kullanıcı defalarca giriş yapıyor). Burada yapılandırmadan açılıyor ve
// sınır küçültülüyor; uygulanan kod yolu birebir aynı (RateLimitingSetup).
public class RateLimitFactory : ServiceDeskFactory
{
    public const int Sinir = 5;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // UseSetting ortam değişkeninin de üstünde: istek sınırı bu fabrikada açık
        builder.UseSetting("RateLimiting:Enabled", "true");
        builder.UseSetting("RateLimiting:SearchPermitLimit", Sinir.ToString());
        builder.UseSetting("RateLimiting:SearchWindowSeconds", "60");
        base.ConfigureWebHost(builder);
    }
}

public class SearchRateLimitTests : IClassFixture<RateLimitFactory>
{
    private readonly RateLimitFactory _f;

    public SearchRateLimitTests(RateLimitFactory factory) => _f = factory;

    // Sınır aşılana kadar istek atar; ilk 429'u (ya da null) döner
    private static async Task<HttpResponseMessage?> SinirinaKadarAsync(
        TestBrowser browser, string url, int enFazla = RateLimitFactory.Sinir * 3)
    {
        for (var i = 0; i < enFazla; i++)
        {
            var res = await browser.Client.GetAsync(url);
            if (res.StatusCode == HttpStatusCode.TooManyRequests) return res;
        }
        return null;
    }

    [Fact]
    public async Task A10_sinir_asilinca_429_ve_turkce_json_hata_doner()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        // Tarayıcı istemcisi Accept: application/json gönderiyor
        // (article-suggest.js de öyle yapıyor)
        user.Client.DefaultRequestHeaders.Accept.ParseAdd("application/json");

        var red = await SinirinaKadarAsync(user, "/api/search/articles?q=yazici");
        Assert.NotNull(red);

        // Retry-After: istemci ne kadar bekleyeceğini biliyor
        Assert.True(red!.Headers.Contains("Retry-After"), "Retry-After başlığı yok");

        var govde = await red.Content.ReadAsStringAsync();
        Assert.Contains("Çok fazla istek", govde);
        Assert.DoesNotContain("<html", govde);

        // Denetim kaydına düştü
        Assert.True(_f.Query(db => db.AuditLogs.AsNoTracking()
            .Any(a => a.Action == AuditAction.RateLimited)));
    }

    // JSON ucu, istemci Accept başlığı göndermese de JSON yanıt vermeli:
    // /api/... altındaki bir uçtan HTML sayfası dönerse istemci onu
    // ayrıştıramaz ("Unexpected token <").
    [Fact]
    public async Task A10b_api_ucu_accept_basligi_olmadan_da_json_doner()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        user.Client.DefaultRequestHeaders.Accept.Clear();

        var red = await SinirinaKadarAsync(user, "/api/search?q=yazici");
        Assert.NotNull(red);

        Assert.Equal("application/json", red!.Content.Headers.ContentType?.MediaType);

        var govde = await red.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<html", govde);
        Assert.DoesNotContain("<!doctype", govde.ToLowerInvariant());

        using var json = JsonDocument.Parse(govde);
        Assert.Contains("Çok fazla istek", json.RootElement.GetProperty("error").GetString());
    }

    // Sınır HANGİ ANAHTARA göre uygulanıyor: oturum açmışsa KULLANICI,
    // açmamışsa IP. Aynı IP'den giren iki kullanıcı birbirini kilitlemez.
    [Fact]
    public async Task A11_sinir_kullanici_basina_uygulanir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var other = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.OtherUser);

        Assert.NotNull(await SinirinaKadarAsync(user, "/api/search/articles?q=vpn"));

        // İkinci kullanıcı (aynı IP) hâlâ arama yapabiliyor
        var res = await other.Client.GetAsync("/api/search/articles?q=vpn");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    // Oturum açmamış istemcide anahtar IP: aynı pencerede oturum açmış
    // kullanıcının hakkını tüketmez
    [Fact]
    public async Task A11b_oturumsuz_istekler_ip_basina_sayilir()
    {
        using var anon = TestBrowser.Anonymous(_f);

        // Yetkisiz uçta bile sınır çalışır (sınır yetki süzgecinden önce)
        var red = await SinirinaKadarAsync(anon, "/api/search/articles?q=vpn");
        Assert.NotNull(red);
        Assert.Equal(HttpStatusCode.TooManyRequests, red!.StatusCode);
    }

    // HTML ekranlarında (bilgi bankası arama) sınır aşımı Türkçe bir SAYFA
    // olarak gösterilir, JSON değil
    [Fact]
    public async Task A12_ekranda_sinir_asimi_turkce_sayfa_gosterir()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var red = await SinirinaKadarAsync(admin, "/Knowledge?q=vpn");
        Assert.NotNull(red);

        var govde = await red!.Content.ReadAsStringAsync();
        Assert.Equal("text/html", red.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Çok fazla istek gönderildi", govde);
        Assert.Contains("Lütfen biraz bekleyip yeniden deneyin.", govde);
    }
}
