using System.Net;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// CHATBOT UÇTAN UCA (Chatbot:Provider = Logging, dış servise gidilmez)
//
//   • Bilinen soru makale bağlantısıyla cevaplanır
//   • Cevapsız soru akışı: soru kaydı → Cevapsız Sorular listesi → makale
//     yazma → onay → Resolve ile bağlama → aynı soru artık cevaplanır
//   • Hata durumları, "Talebim ne durumda?", talep taslağı ve "Yeni sohbet"
public class ChatbotFlowTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public ChatbotFlowTests(ServiceDeskFactory factory) => _f = factory;

    [Fact]
    public async Task Bilinen_soru_makale_baglantisiyla_cevaplanir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var (status, json) = await user.PostJsonAsync("/Chatbot/Ask", new { question = "vpn bağlantım sık sık kopuyor" });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(json.GetProperty("answered").GetBoolean());
        Assert.True(json.GetProperty("aiUsed").GetBoolean());          // Logging sağlayıcısı cevap verdi
        Assert.Contains("VPN bağlantı sorunları", json.GetProperty("text").GetString());

        var makale = json.GetProperty("articles")[0];
        Assert.Equal(_f.PublishedArticleId, makale.GetProperty("id").GetInt32());
        Assert.Equal($"/Knowledge/Details/{_f.PublishedArticleId}", makale.GetProperty("url").GetString());
    }

    [Fact]
    public async Task Cevapsiz_soru_akisi_uctan_uca()
    {
        const string soru = "toplanti odasi projektor bozuk";
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        // 1) Bilgi bankasında karşılığı olmayan soru: cevap yok, talep önerilir
        var (_, cevap) = await user.PostJsonAsync("/Chatbot/Ask", new { question = soru });
        Assert.False(cevap.GetProperty("answered").GetBoolean());
        Assert.Equal("/Portal/Create", cevap.GetProperty("createTicketUrl").GetString());

        // 2) Soru kaydedildi ve Cevapsız Sorular listesinde görünüyor
        var kayit = _f.Query(db => db.ChatbotQuestions.Single(q => q.Text == soru));
        Assert.False(kayit.IsResolved);
        Assert.Contains(soru, await agent.GetHtmlAsync("/Chatbot/Unanswered"));

        // 3) "Makale yaz" bağlantısı soruyu yeni makalenin başlığına yazar
        Assert.Contains($"value=\"{soru}\"", await agent.GetHtmlAsync("/Knowledge/Edit?title=" + Uri.EscapeDataString(soru)));

        // 4) Makale yazılır, onaya gönderilir ve yönetici onaylar
        var r = await agent.PostFormAsync("/Knowledge/Edit",
            ("title", soru), ("body", "Projektor kablosunu ve kumandanin pilini kontrol edin; sorun surerse talep acin."));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var makaleId = _f.Query(db => db.KnowledgeArticles.Single(a => a.Title == soru).Id);

        await agent.PostFormAsync($"/Knowledge/Submit/{makaleId}");
        await admin.PostFormAsync($"/Knowledge/Approve/{makaleId}");
        Assert.Equal(KnowledgeArticleStatus.Published,
            _f.Query(db => db.KnowledgeArticles.Single(a => a.Id == makaleId).Status));

        // 5) Soru makaleye bağlanıp kapatılır
        r = await agent.PostFormAsync($"/Chatbot/Resolve/{kayit.Id}", ("articleId", makaleId.ToString()));
        Assert.Equal("/Chatbot/Unanswered", r.Location());

        var kapanan = _f.Query(db => db.ChatbotQuestions.Single(q => q.Id == kayit.Id));
        Assert.True(kapanan.IsResolved);
        Assert.Equal(makaleId, kapanan.ArticleId);

        // 6) Aynı soru artık yeni makaleyle cevaplanıyor
        var (_, yeniCevap) = await user.PostJsonAsync("/Chatbot/Ask", new { question = soru });
        Assert.True(yeniCevap.GetProperty("answered").GetBoolean());
        Assert.Equal(makaleId, yeniCevap.GetProperty("articles")[0].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Faydasiz_bulunan_cevap_cevapsiz_sorulara_duser()
    {
        const string soru = "vpn kopuyor ama makale ise yaramadi";
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var (status, json) = await user.PostJsonAsync("/Chatbot/Feedback", new { question = soru, helpful = false });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("iletildi", json.GetProperty("message").GetString());
        Assert.True(_f.Query(db => db.ChatbotQuestions.Any(q => q.Text == soru && !q.IsResolved)));
    }

    [Fact]
    public async Task Cok_kisa_soru_400_ve_turkce_mesaj_doner()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var (status, json) = await user.PostJsonAsync("/Chatbot/Ask", new { question = "ab" });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("Soru en az 3 karakter olmalı.", json.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Json_olmayan_istek_kabul_edilmez()
    {
        // Başka siteden form ile gönderilen istek (CSRF) JSON gövde kuralına takılır
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var res = await user.Client.PostAsync("/Chatbot/Ask",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["question"] = "vpn kopuyor" }));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, res.StatusCode);
    }

    [Fact]
    public async Task Oturumsuz_istek_girise_yonlendirilir()
    {
        using var anonim = TestBrowser.Anonymous(_f);

        var res = await anonim.Client.PostAsync("/Chatbot/Ask", System.Net.Http.Json.JsonContent.Create(new { question = "vpn" }));

        Assert.Equal("/Account/Login", res.Location());
    }

    [Fact]
    public async Task Talebim_ne_durumda_yalnizca_kendi_taleplerini_gosterir()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var (_, json) = await user.PostJsonAsync("/Chatbot/Ask", new { question = "Talebim ne durumda?" });

        var metin = json.GetProperty("text").GetString();
        Assert.Equal("Henüz açtığınız bir talep yok.", metin);       // bu kullanıcının talebi yok
        Assert.DoesNotContain("Diger kullanicinin", metin);           // başkasının talebi bağlama girmedi
    }

    [Fact]
    public async Task Sla_cipi_yururlukteki_politikalari_listeler()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var (status, json) = await user.GetJsonAsync("/Chatbot/Sla");

        Assert.Equal(HttpStatusCode.OK, status);
        var kritik = json.GetProperty("items")[0];       // en yüksek öncelik ilk sırada
        Assert.Equal("Kritik", kritik.GetProperty("priority").GetString());
        Assert.Equal("30 dk", kritik.GetProperty("firstResponse").GetString());
        Assert.Equal("4 saat", kritik.GetProperty("resolution").GetString());
        Assert.Equal("7/24", kritik.GetProperty("hours").GetString());
    }

    [Fact]
    public async Task Talep_taslagi_formu_doldurur_ve_yeni_sohbet_gecmisi_siler()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        // Sohbet yokken taslak üretilmez, boş forma gidilir
        var (_, bos) = await user.PostJsonAsync("/Chatbot/SuggestTicket", new { });
        Assert.False(bos.GetProperty("suggested").GetBoolean());

        await user.PostJsonAsync("/Chatbot/Ask", new { question = "yazici kagit sikistiriyor" });

        var (_, oneri) = await user.PostJsonAsync("/Chatbot/SuggestTicket", new { });
        Assert.True(oneri.GetProperty("suggested").GetBoolean());
        Assert.Equal("yazici kagit sikistiriyor", oneri.GetProperty("title").GetString());

        // "Formu doldur": taslak formu doldurur (talep kullanıcı gönderince açılır)
        var form = await user.GetHtmlAsync(oneri.GetProperty("fillUrl").GetString()!);
        Assert.Contains("value=\"yazici kagit sikistiriyor\"", form);
        Assert.False(_f.Query(db => db.Tickets.Any(t => t.Title == "yazici kagit sikistiriyor")));

        // "Yeni sohbet" geçmişi siler: artık taslak çıkmaz
        var (resetStatus, _) = await user.PostJsonAsync("/Chatbot/Reset", new { });
        Assert.Equal(HttpStatusCode.OK, resetStatus);

        var (_, sonra) = await user.PostJsonAsync("/Chatbot/SuggestTicket", new { });
        Assert.False(sonra.GetProperty("suggested").GetBoolean());
    }

    [Fact]
    public async Task Chatbot_yalnizca_oturum_acmis_kullaniciya_gosterilir()
    {
        using var anonim = TestBrowser.Anonymous(_f);
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        Assert.DoesNotContain("id=\"chatPanel\"", await anonim.GetHtmlAsync("/Account/Login"));
        Assert.Contains("id=\"chatPanel\"", await user.GetHtmlAsync("/Portal"));        // _PortalLayout
        Assert.Contains("id=\"chatPanel\"", await agent.GetHtmlAsync("/Dashboard"));    // _Layout

        // Menüde Cevapsız Sorular bağlantısı (yönetim paneli)
        Assert.Contains("href=\"/Chatbot/Unanswered\"", await agent.GetHtmlAsync("/Dashboard"));
    }
}
