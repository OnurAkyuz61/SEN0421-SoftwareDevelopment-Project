using System.Net;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Models;

namespace ServiceDesk.Tests.Integration;

// TALEP YAŞAM DÖNGÜSÜ: aç → ata → yorum → çöz → anket
// Her adım gerçek form gönderimiyle (antiforgery belirteciyle) yapılır,
// sonuç veritabanından doğrulanır.
public class TicketLifecycleTests : IClassFixture<ServiceDeskFactory>
{
    private readonly ServiceDeskFactory _f;

    public TicketLifecycleTests(ServiceDeskFactory factory) => _f = factory;

    [Fact]
    public async Task Ac_ata_yorumla_coz_ve_anket_doldur()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);
        var userId = _f.UserIdOf(ServiceDeskFactory.User);
        var agentId = _f.UserIdOf(ServiceDeskFactory.Agent);

        // 1) Kullanıcı portaldan talep açar
        var baslik = "Muhasebe yazicisi cikti vermiyor " + Guid.NewGuid().ToString("N")[..6];
        var r = await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik),
            ("Description", "Sabahtan beri belgeler yazdirma kuyrugunda bekliyor."),
            ("Type", "Incident"),
            ("Priority", "Medium"),
            ("CategoryId", "2"));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        var talep = _f.Query(db => db.Tickets.AsNoTracking().Single(t => t.Title == baslik));
        Assert.Equal(TicketStatus.New, talep.Status);
        Assert.Equal(userId, talep.RequesterId);
        Assert.NotNull(talep.Number);
        Assert.NotNull(talep.SlaPolicyId);            // SLA politikası uygulandı
        Assert.True(talep.SlaDueAt > talep.CreatedAt);
        var id = talep.Id;

        // 2) Destek personeli talebi kendine atar
        r = await agent.PostFormAsync($"/Tickets/Assign/{id}", ("assigneeId", agentId.ToString()));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        // 3) Kullanıcıya görünen yanıt yazar (ilk yanıt SLA'sı kapanır)
        r = await agent.PostFormAsync($"/Tickets/AddComment/{id}",
            ("body", "Yazdirma kuyrugu temizlendi, tekrar dener misiniz?"), ("isInternal", "false"));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        // 4) Talebi çözer: çözüm kodu ve kök neden zorunlu
        r = await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}",
            ("status", "Resolved"), ("resolutionCode", "Fixed"), ("rootCause", "Yazdirma kuyrugu takilmisti."));
        Assert.Equal($"/Tickets/Details/{id}", r.Location());

        // 5) Kullanıcı memnuniyet anketini doldurur (aktif 3 soru: q1, q2, q3)
        r = await user.PostFormAsync($"/Portal/Feedback/{id}",
            ("q1", "5"), ("q2", "5"), ("q3", "4"), ("comment", "Hizli cozuldu, tesekkurler."));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        // Sonuç
        var son = _f.Query(db => db.Tickets.AsNoTracking()
            .Include(t => t.Survey)!.ThenInclude(s => s!.Answers)
            .Single(t => t.Id == id));

        Assert.Equal(TicketStatus.Resolved, son.Status);
        Assert.Equal(agentId, son.AssigneeId);
        Assert.NotNull(son.FirstRespondedAt);
        Assert.NotNull(son.ResolvedAt);
        Assert.Equal(ResolutionCode.Fixed, son.ResolutionCode);
        Assert.NotNull(son.Survey);
        Assert.Equal(3, son.Survey!.Answers.Count);

        Assert.Equal(1, _f.Query(db => db.TicketComments.Count(c => c.TicketId == id && !c.IsInternal)));

        // Değişiklik geçmişi (ISO 9001 md. 7.5): atama ve durum değişikliği iz bıraktı
        var alanlar = _f.Query(db => db.TicketHistories.Where(h => h.TicketId == id).Select(h => h.Field).ToList());
        Assert.Contains("Atanan", alanlar);
        Assert.Contains("Durum", alanlar);

        // Kullanıcı talebine bir yanıt bildirimi aldı
        Assert.True(_f.Query(db => db.Notifications.Any(n => n.RecipientId == userId && n.TicketId == id)));
    }

    [Fact]
    public async Task Cozum_kodu_olmadan_talep_kapatilamaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);
        using var agent = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.Agent);

        var baslik = "Kapanis kurali denemesi " + Guid.NewGuid().ToString("N")[..6];
        await user.PostFormAsync("/Portal/Create", "/Portal/Create",
            ("Title", baslik), ("Description", "Deneme"), ("Type", "Incident"), ("Priority", "Low"), ("CategoryId", "3"));
        var id = _f.Query(db => db.Tickets.Single(t => t.Title == baslik).Id);

        await agent.PostFormAsync($"/Tickets/ChangeStatus/{id}", ("status", "Resolved"));

        Assert.Equal(TicketStatus.New, _f.Query(db => db.Tickets.Single(t => t.Id == id).Status));
    }

    [Fact]
    public async Task Kullanici_baskasinin_talebine_anket_dolduramaz()
    {
        using var user = await TestBrowser.LoginAsync(_f, ServiceDeskFactory.User);

        var r = await user.PostFormAsync($"/Portal/Feedback/{_f.OtherUsersTicketId}", ("q1", "1"), ("q2", "1"), ("q3", "1"));

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.False(_f.Query(db => db.SurveyResponses.Any(s => s.TicketId == _f.OtherUsersTicketId)));
    }
}
