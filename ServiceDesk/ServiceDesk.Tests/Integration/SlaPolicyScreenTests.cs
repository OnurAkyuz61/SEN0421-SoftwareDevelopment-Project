namespace ServiceDesk.Tests.Integration;

// SLA politikaları ekranı (Sprint 4): sürüm sütunu gerçekten numara basıyor mu?
// Razor "v@p.Version" yazımını e-posta adresi sanıp düz metin bırakıyordu;
// ekranda sürüm yerine "v@p.Version" görünüyordu (macOS UAT bulgusu, 03.12.2026).
public class SlaPolicyScreenTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public SlaPolicyScreenTests(ServiceDeskFactory factory) => _f = factory;

    [Fact]
    public async Task Politika_listesi_surum_numarasini_basar()
    {
        using var admin = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Admin);

        var html = await admin.GetHtmlAsync("/SlaPolicies");

        Assert.DoesNotContain("@p.Version", html);
        Assert.Matches(@">v\d+</td>", html);
    }
}
