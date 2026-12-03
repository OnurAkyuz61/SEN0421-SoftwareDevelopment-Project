using System.Net;

namespace ServiceDesk.Tests.Integration;

// Personel eforu (yanıta girilen "harcanan süre") iç bir iş kaydıdır: destek
// ekranında ve efor raporunda görünür, talep sahibinin portalında görünmez.
// macOS UAT bulgusu (03.12.2026): portal yazışmasında "45 dk" etiketi çıkıyordu.
public class PortalEforGizlilikTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public PortalEforGizlilikTests(ServiceDeskFactory factory) => _f = factory;

    [Fact]
    public async Task Harcanan_sure_portalda_gorunmez_destek_ekraninda_gorunur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var baslik = $"Efor gizliligi {Guid.NewGuid():N}"[..28];
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Yazici cikti vermiyor."),
            ("Type", "Incident"), ("Priority", "Medium"), ("CategoryId", "2"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var id = _f.Query(db => db.Tickets.Single(t => t.Title == baslik).Id);

        r = await agent.PostMultipartAsync($"/Tickets/AddComment/{id}", $"/Tickets/Details/{id}",
            new[] { ("body", "Yazici surucusu yeniden kuruldu."), ("isInternal", "false"), ("workMinutes", "47") });
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        var portal = await user.GetHtmlAsync($"/Portal/Details/{id}");
        Assert.Contains("Yazici surucusu yeniden kuruldu.", portal);   // yanıt görünür
        Assert.DoesNotContain("47 dk", portal);                         // süresi görünmez

        var destek = await agent.GetHtmlAsync($"/Tickets/Details/{id}");
        Assert.Contains("47 dk", destek);
    }
}
