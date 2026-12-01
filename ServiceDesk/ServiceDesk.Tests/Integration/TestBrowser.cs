using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// Testte bir kullanıcının tarayıcısı: çerezleri (oturum + antiforgery) tutar,
// yönlendirmeyi izlemez. Formlar gerçek sayfadan alınan antiforgery
// belirteciyle gönderilir.
public sealed class TestBrowser : IDisposable
{
    private static readonly Regex TokenInput = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"", RegexOptions.Compiled);

    // Her rolün açabildiği, antiforgery belirteci içeren sayfa
    private const string DefaultTokenPage = "/Profile";

    public HttpClient Client { get; }

    private TestBrowser(HttpClient client) => Client = client;

    public static TestBrowser Anonymous(ServiceDeskFactory factory) => new(factory.CreateBrowserClient());

    // Performans ölçümü (PerfFactory) gerçek demo hesaplarıyla girer; oradaki
    // şifreler ServiceDeskFactory.Password'den farklı olduğu için ayrı kurucu.
    public static TestBrowser Anonymous(HttpClient client) => new(client);

    // Gerçek giriş akışı: şifre → OTP kanalı (SMS) → 6 haneli kod → rol bazlı yönlendirme
    public static async Task<TestBrowser> LoginAsync(ServiceDeskFactory factory, TestAccount account) =>
        await LoginAsync(factory.CreateBrowserClient(), factory.Sms, account, ServiceDeskFactory.Password);

    // Giriş akışının fabrikadan bağımsız hâli: hem entegrasyon testleri hem
    // performans ölçümü aynı yolu kullanır.
    public static async Task<TestBrowser> LoginAsync(
        HttpClient client, FakeSmsSender sms, TestAccount account, string password)
    {
        var browser = Anonymous(client);

        var r = await browser.PostFormAsync("/Account/Login", "/Account/Login",
            ("Email", account.Email), ("Password", password));
        Assert.Equal("/Account/OtpChannel", r.Location());

        r = await browser.PostFormAsync("/Account/OtpChannel", "/Account/OtpChannel", ("Channel", "Sms"));
        Assert.Equal("/Account/OtpVerify", r.Location());

        var code = sms.LastCodeFor(account.Phone);
        Assert.NotNull(code);

        r = await browser.PostFormAsync("/Account/OtpVerify", "/Account/OtpVerify", ("Code", code!));
        Assert.Equal(account.Role == UserRole.User ? "/Portal" : "/Dashboard", r.Location());

        return browser;
    }

    public async Task<string> GetTokenAsync(string pageUrl = DefaultTokenPage)
    {
        var res = await Client.GetAsync(pageUrl);
        Assert.True(res.StatusCode == HttpStatusCode.OK,
            $"{pageUrl} açılamadı: {(int)res.StatusCode} {res.Headers.Location}");

        var match = TokenInput.Match(await res.Content.ReadAsStringAsync());
        Assert.True(match.Success, $"{pageUrl} sayfasında antiforgery alanı bulunamadı");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    // Form gönderimi (application/x-www-form-urlencoded + antiforgery belirteci)
    public async Task<HttpResponseMessage> PostFormAsync(string url, string tokenPage,
                                                         params (string Key, string Value)[] fields)
    {
        var token = await GetTokenAsync(tokenPage);
        var body = fields
            .Select(f => new KeyValuePair<string, string>(f.Key, f.Value))
            .Append(new KeyValuePair<string, string>("__RequestVerificationToken", token));
        return await Client.PostAsync(url, new FormUrlEncodedContent(body));
    }

    public Task<HttpResponseMessage> PostFormAsync(string url, params (string Key, string Value)[] fields) =>
        PostFormAsync(url, DefaultTokenPage, fields);

    // Dosya yüklemeli form (multipart/form-data). Kanıt / ek dosya akışları
    // UploadPolicy'nin imza kontrolünden geçtiği için içerik gerçek bir dosya
    // başlığıyla verilmelidir (bkz. PngBytes).
    public async Task<HttpResponseMessage> PostMultipartAsync(
        string url, string tokenPage,
        (string Key, string Value)[] fields,
        params (string Field, string FileName, byte[] Content, string ContentType)[] files)
    {
        var token = await GetTokenAsync(tokenPage);

        using var form = new MultipartFormDataContent();
        foreach (var f in fields)
            form.Add(new StringContent(f.Value), f.Key);
        form.Add(new StringContent(token), "__RequestVerificationToken");

        foreach (var f in files)
        {
            var dosya = new ByteArrayContent(f.Content);
            dosya.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(f.ContentType);
            form.Add(dosya, f.Field, f.FileName);
        }

        return await Client.PostAsync(url, form);
    }

    // İmza kontrolünden geçen en küçük geçerli PNG (8 baytlık PNG başlığı +
    // dolgu). UploadPolicy yalnızca dosyanın BAŞINDAKİ imzaya bakar.
    public static byte[] PngBytes(int size = 256)
    {
        var bytes = new byte[Math.Max(16, size)];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        for (var i = 8; i < bytes.Length; i++) bytes[i] = (byte)(i % 251);
        return bytes;
    }

    // JSON uçları (chatbot): gövde application/json, cevap JsonElement
    public async Task<(HttpStatusCode Status, JsonElement Body)> PostJsonAsync(string url, object payload)
    {
        var res = await Client.PostAsJsonAsync(url, payload);
        var text = await res.Content.ReadAsStringAsync();
        var json = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        return (res.StatusCode, json);
    }

    public async Task<(HttpStatusCode Status, JsonElement Body)> GetJsonAsync(string url)
    {
        var res = await Client.GetAsync(url);
        var text = await res.Content.ReadAsStringAsync();
        var json = string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
        return (res.StatusCode, json);
    }

    public async Task<string> GetHtmlAsync(string url)
    {
        var res = await Client.GetAsync(url);
        Assert.True(res.StatusCode == HttpStatusCode.OK, $"{url} açılamadı: {(int)res.StatusCode} {res.Headers.Location}");
        // Razor Türkçe karakterleri &#x...; olarak kodlar; karşılaştırma için çözülür
        return WebUtility.HtmlDecode(await res.Content.ReadAsStringAsync());
    }

    public void Dispose() => Client.Dispose();
}

public static class ResponseExtensions
{
    // Yönlendirme adresinin yolu (sorgu dizesi olmadan)
    public static string? Location(this HttpResponseMessage response)
    {
        var location = response.Headers.Location;
        if (location == null) return null;

        var path = location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString;
        var q = path.IndexOf('?');
        return q >= 0 ? path[..q] : path;
    }
}
