using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ServiceDesk.Data;
using ServiceDesk.Filters;
using ServiceDesk.Models;
using ServiceDesk.Services;
using ServiceDesk.Services.Chatbot;
using ServiceDesk.Services.Search;

namespace ServiceDesk.Controllers;

// CHATBOT ("Destek Asistanı") arka ucu.
// Arayüz: Views/Shared/_ChatbotPartial.cshtml + wwwroot/js/chatbot.js
//
//   POST /Chatbot/Ask            { question }          soru → cevap
//   POST /Chatbot/Feedback       { question, helpful } faydasız cevap "Cevapsız sorular"a düşer
//   POST /Chatbot/SuggestTicket  { }                   konuşmadan talep taslağı (form kullanıcı onayıyla dolar)
//   POST /Chatbot/Reset          { }                   "Yeni sohbet": oturumdaki geçmişi siler
//   GET  /Chatbot/Sla                                   SLA süreleri (hızlı yanıt çipi)
//   GET  /Chatbot/Unanswered                            yönetim: cevaplanamayan sorular
//   POST /Chatbot/Resolve                               yönetim: soruyu makaleye bağlayıp kapatır
//
// Cevap akışı: soru SearchService ile bilgi bankasında aranır, bulunan
// yayındaki makaleler modele bağlam olarak verilir (RAG, ChatbotEngine).
// Yapay zekâ kapalıysa / hata verirse aynı arama sonucu gösterilir.
// Karşılığı olmayan soru kaydedilir; yönetim "Cevapsız sorular" listesinden
// bilgi bankasının eksiklerini görür ve makale yazınca soruyu kapatır.
//
// JSON uçları [FromBody] ile çalışır: tarayıcı başka bir siteden
// application/json gövdeli isteği ön kontrol (CORS) olmadan gönderemez.
[AuthorizeRole]
public class ChatbotController : Controller
{
    private const int MinQuestionLength = 3;
    private const int MaxQuestionLength = 500;

    // Yapay zekâ kapalıyken gösterilecek en fazla makale
    private const int MaxKeywordAnswers = 3;

    // "Talebim ne durumda?" cevabında özetlenecek son talep sayısı
    private const int MaxStatusTickets = 5;

    private readonly AppDbContext _db;
    private readonly SearchService _search;
    private readonly CurrentUser _current;
    private readonly ChatbotEngine _engine;
    private readonly ChatbotQuota _quota;
    private readonly ChatbotSettings _cfg;
    private readonly ILogger<ChatbotController> _log;

    public ChatbotController(AppDbContext db, SearchService search, CurrentUser current,
                             ChatbotEngine engine, ChatbotQuota quota,
                             IOptions<ChatbotSettings> cfg, ILogger<ChatbotController> log)
    {
        _db = db;
        _search = search;
        _current = current;
        _engine = engine;
        _quota = quota;
        _cfg = cfg.Value;
        _log = log;
    }

    public record AskRequest(string? Question);
    public record FeedbackRequest(string? Question, bool Helpful);
    public record EmptyRequest;
    public record ArticleLink(int Id, string Title, string? Url);

    private ISession Session => HttpContext.Session;

    // POST /Chatbot/Ask  { "question": "vpn bağlantım kopuyor" }
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Chatbot)]
    public async Task<IActionResult> Ask([FromBody] AskRequest? req)
    {
        var soru = Clean(req?.Question);
        if (soru.Length < MinQuestionLength)
            return BadRequest(new ApiError($"Soru en az {MinQuestionLength} karakter olmalı."));

        var me = _current.User!;
        if (_quota.Check(me.Id) is { } limit)
            return StatusCode(StatusCodes.Status429TooManyRequests, new ApiError(limit));

        var history = ChatbotSession.GetHistory(Session);
        var token = HttpContext.RequestAborted;

        ChatbotReply reply;
        var links = new List<ArticleLink>();
        bool answered;
        string tur;

        if (ChatbotPrompt.IsStatusQuestion(soru))
        {
            // Bağlama YALNIZCA oturumdaki kullanıcının kendi talepleri girer
            // (api/portal/tickets ile aynı kural: RequesterId == me.Id)
            var talepler = await MyTicketsAsync(me.Id);
            reply = await _engine.TicketStatusAsync(soru, talepler, history, token);
            answered = true;
            tur = "talep-durumu";
        }
        else
        {
            var adet = _engine.AiEnabled ? _cfg.ContextArticleCount : MaxKeywordAnswers;
            var makaleler = await _search.AnswerQuery(soru)
                .Take(adet)
                .Select(a => new ContextArticle(a.Id, a.Title, a.Body))
                .ToListAsync(token);

            links = makaleler
                .Select(a => new ArticleLink(a.Id, a.Title, Url.Action("Details", "Knowledge", new { id = a.Id })))
                .ToList();

            reply = await _engine.AnswerAsync(soru, makaleler, history, token);
            answered = makaleler.Count > 0;
            tur = "soru";

            // Bilgi bankasında karşılığı yok: soru "Cevapsız sorular" listesine düşer
            if (!answered) await RecordQuestionAsync(soru);
        }

        _quota.Record(me.Id, reply.TotalTokens);
        ChatbotSession.Append(Session, soru, reply.Text, _cfg.MaxHistoryMessages);

        // Konuşma kaydı. KVKK: soru maskeli yazılır, cevap metni loglanmaz.
        _log.LogInformation(
            "Chatbot: kullanıcı {UserId}, tür {Kind}, yapay zekâ {UsedAi}, soru \"{Question}\", makaleler [{Articles}], süre {ElapsedMs} ms, token {PromptTokens}+{CompletionTokens}",
            me.Id, tur, reply.UsedAi, PiiMasker.Mask(soru), string.Join(",", links.Select(l => l.Id)),
            reply.ElapsedMs, reply.PromptTokens, reply.CompletionTokens);

        return Json(new
        {
            answered,
            text = reply.Text,
            articles = links,
            info = reply.Info,
            aiUsed = reply.UsedAi,
            createTicketUrl = answered ? null : Url.Action("Create", "Portal")
        });
    }

    // Cevabın altındaki "faydalı / faydasız" düğmeleri.
    // Faydasız bulunan cevabın sorusu "Cevapsız sorular" listesine düşer.
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Search)]
    public async Task<IActionResult> Feedback([FromBody] FeedbackRequest? req)
    {
        var soru = Clean(req?.Question);
        if (req == null || soru.Length < MinQuestionLength)
            return BadRequest(new ApiError("Geri bildirim için soru bulunamadı."));

        _log.LogInformation("Chatbot geri bildirimi: kullanıcı {UserId}, faydalı {Helpful}, soru \"{Question}\"",
            _current.User!.Id, req.Helpful, PiiMasker.Mask(soru));

        if (req.Helpful)
            return Json(new { message = "Geri bildiriminiz için teşekkürler." });

        await RecordQuestionAsync(soru);
        return Json(new { message = "Teşekkürler. Soru destek ekibine iletildi; bilgi bankası bu konuda geliştirilecek." });
    }

    // Konuşmadan talep taslağı üretir ve oturuma yazar. Talep burada AÇILMAZ:
    // kullanıcı "Formu doldur" derse Portal/Create?fromChatbot=true formu
    // taslakla dolar, kullanıcı kontrol edip kendisi gönderir.
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Chatbot)]
    public async Task<IActionResult> SuggestTicket([FromBody] EmptyRequest? req)
    {
        var createUrl = Url.Action("Create", "Portal");
        var history = ChatbotSession.GetHistory(Session);
        if (!history.Any(m => m.Role == "user"))
            return Json(new { suggested = false, createUrl });

        var me = _current.User!;
        if (_quota.Check(me.Id) is { } limit)
            return StatusCode(StatusCodes.Status429TooManyRequests, new ApiError(limit));

        var kategoriler = await _db.Categories.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();

        var oneri = await _engine.SuggestTicketAsync(history, kategoriler.Select(c => c.Name).ToList(),
                                                     HttpContext.RequestAborted);
        _quota.Record(me.Id, oneri.Tokens);

        var kategori = kategoriler.FirstOrDefault(c => c.Name == oneri.Category);
        ChatbotSession.SaveDraft(Session, new TicketDraft(oneri.Title, oneri.Description, kategori?.Id));

        return Json(new
        {
            suggested = true,
            title = oneri.Title,
            description = oneri.Description,
            category = kategori?.Name,
            aiUsed = oneri.UsedAi,
            fillUrl = Url.Action("Create", "Portal", new { fromChatbot = true }),
            createUrl
        });
    }

    // "Yeni sohbet": oturumdaki geçmiş ve taslak silinir
    [HttpPost]
    public IActionResult Reset([FromBody] EmptyRequest? req)
    {
        ChatbotSession.Clear(Session);
        return Json(new { ok = true });
    }

    // Hızlı yanıt çipi "SLA süreleri": yürürlükteki SLA politikaları
    [HttpGet]
    [EnableRateLimiting(RateLimitPolicies.Search)]
    public async Task<IActionResult> Sla()
    {
        var now = AppTime.UtcNow;
        var politikalar = await _db.SlaPolicies.AsNoTracking()
            .Where(p => p.IsActive && (p.EffectiveTo == null || p.EffectiveTo > now))
            .OrderByDescending(p => p.Priority).ThenBy(p => p.Name)
            .ToListAsync();

        return Json(new
        {
            items = politikalar.Select(p => new
            {
                name = p.Name,
                priority = Ui.PriorityText(p.Priority),
                type = p.AppliesToType == null ? null : Ui.TypeText(p.AppliesToType.Value),
                firstResponse = Duration(p.FirstResponseMinutes),
                resolution = Duration(p.ResolutionMinutes),
                hours = p.BusinessHoursOnly ? "mesai saatleri içinde" : "7/24"
            })
        });
    }

    // Yönetim: chatbot'un cevaplayamadığı sorular (bilgi bankası eksikleri)
    [AuthorizeRole(UserRole.Agent, UserRole.Admin)]
    public async Task<IActionResult> Unanswered(bool resolved = false, int page = 1)
    {
        var (list, pager) = await _db.ChatbotQuestions.AsNoTracking()
            .Where(q => q.IsResolved == resolved)
            .OrderByDescending(q => q.AskCount).ThenByDescending(q => q.LastAskedAt)
            .ToPageAsync(page);

        ViewBag.Resolved = resolved;
        ViewBag.Pager = pager;
        ViewBag.Articles = await _db.KnowledgeArticles.AsNoTracking()
            .Where(a => a.Status == KnowledgeArticleStatus.Published).OrderBy(a => a.Title)
            .Select(a => new KnowledgeArticle { Id = a.Id, Title = a.Title })
            .ToListAsync();
        return View(list);
    }

    // Soruyu ele alındı olarak kapatır; varsa yazılan makaleye bağlar
    [HttpPost, ValidateAntiForgeryToken]
    [AuthorizeRole(UserRole.Agent, UserRole.Admin)]
    public async Task<IActionResult> Resolve(int id, int? articleId)
    {
        var q = await _db.ChatbotQuestions.FirstOrDefaultAsync(x => x.Id == id);
        if (q == null) return NotFound();

        if (articleId != null && !await _db.KnowledgeArticles.AnyAsync(a => a.Id == articleId))
        {
            TempData["Err"] = "Seçilen makale bulunamadı.";
            return RedirectToAction(nameof(Unanswered));
        }

        q.IsResolved = true;
        q.ResolvedAt = AppTime.UtcNow;
        q.ArticleId = articleId;
        await _db.SaveChangesAsync();

        TempData["Ok"] = "Soru ele alındı olarak işaretlendi.";
        return RedirectToAction(nameof(Unanswered));
    }

    // ───── Yardımcılar ───────────────────────────────────────────────────

    private static string Clean(string? text)
    {
        var s = Regex.Replace(text ?? "", @"\s+", " ").Trim();
        return s.Length > MaxQuestionLength ? s[..MaxQuestionLength] : s;
    }

    // Cevaplanamayan / faydasız bulunan soru kaydı. Aynı soru açık kayıtta
    // varsa sayaç artar. KVKK: e-posta / telefon maskelenerek saklanır.
    private async Task RecordQuestionAsync(string soru)
    {
        var metin = PiiMasker.Mask(soru);
        var kayit = await _db.ChatbotQuestions.FirstOrDefaultAsync(q => !q.IsResolved && q.Text == metin);
        if (kayit == null)
            _db.ChatbotQuestions.Add(new ChatbotQuestion { Text = metin });
        else
        {
            kayit.AskCount++;
            kayit.LastAskedAt = AppTime.UtcNow;
        }
        await _db.SaveChangesAsync();
    }

    // Oturumdaki kullanıcının son talepleri. Başka kullanıcının talebi hiçbir
    // koşulda bu listeye (dolayısıyla yapay zekâ bağlamına) girmez.
    private async Task<List<TicketLine>> MyTicketsAsync(int userId)
    {
        var talepler = await _db.Tickets.AsNoTracking()
            .Where(t => t.RequesterId == userId)
            .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
            .Take(MaxStatusTickets)
            .ToListAsync();

        return talepler.Select(t => new TicketLine(t.Id, Ui.TicketNo(t), t.Title, Ui.StatusText(t.Status),
                                                   TicketWorkflow.IsOpen(t.Status), t.IsSlaBreached, t.SlaDueAt))
                       .ToList();
    }

    // SLA süresi: 240 → "4 saat", 30 → "30 dk"
    private static string Duration(int minutes) =>
        minutes >= 60 && minutes % 60 == 0 ? $"{minutes / 60} saat" : $"{minutes} dk";
}
