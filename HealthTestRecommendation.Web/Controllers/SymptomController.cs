using HealthTestRecommendation.Application.Services;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Symptom;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
public class SymptomController : Controller
{
    private readonly ISymptomRepository _symptoms;
    private readonly IQuestionRepository _questions;
    private readonly IUserSessionRepository _sessions;
    private readonly SymptomSubmissionService _submission;
    private readonly IUserRepository _users;
    private readonly AppDbContext _db;
    public SymptomController(ISymptomRepository symptoms, IQuestionRepository questions, IUserSessionRepository sessions, SymptomSubmissionService submission, IUserRepository users, AppDbContext db)
    { _symptoms = symptoms; _questions = questions; _sessions = sessions; _submission = submission; _users = users; _db = db; }

    public async Task<IActionResult> Index(CancellationToken ct) => View(await _symptoms.GetAllActiveAsync(ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> StartSession(int[] symptomIds, CancellationToken ct)
    {
        if (symptomIds == null || symptomIds.Length == 0) { TempData["Error"] = "Please select at least one symptom."; return RedirectToAction(nameof(Index)); }
        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");
        var session = await _sessions.AddAsync(new UserSession { UserId = userId.Value, SelectedSymptomIds = string.Join(",", symptomIds) }, ct);
        return RedirectToAction(nameof(FollowUp), new { sessionId = session.Id });
    }

    public async Task<IActionResult> FollowUp(int sessionId, CancellationToken ct)
    {
        var session = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (session == null) return NotFound();
        if (session.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();
        var selected = (session.SelectedSymptomIds ?? "").Split(',').Select(s => int.TryParse(s, out var v) ? v : 0).Where(v => v > 0).Distinct().ToList();
        var q = new List<Question>();
        foreach (var sid in selected) q.AddRange(await _questions.GetBySymptomIdAsync(sid, ct));
        var answered = session.UserResponses.Select(x => x.QuestionId).ToHashSet();
        var pending = q.Where(x => !answered.Contains(x.Id)).ToList();
        if (pending.Count == 0) return RedirectToAction(nameof(Review), new { sessionId });
        var s = await _symptoms.GetByIdAsync(pending.First().SymptomId, ct);
        return View(new FollowUpViewModel { SessionId = sessionId, Questions = pending, CurrentSymptom = s?.Name ?? "Symptom" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveResponses(int sessionId, [FromForm] List<ResponseItem>? responses, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(sessionId, ct);
        if (session == null) return NotFound();
        if (session.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();
        if (responses != null)
        {
            foreach (var r in responses)
            {
                if (r.QuestionId <= 0 || string.IsNullOrWhiteSpace(r.Value)) continue;
                var q = await _db.Questions.FindAsync(new object[] { r.QuestionId }, ct);
                if (q == null) continue;
                _db.UserResponses.Add(new UserResponse { SessionId = sessionId, QuestionId = q.Id, SymptomId = q.SymptomId, Value = r.Value.Trim() });
            }
            await _db.SaveChangesAsync(ct);
        }
        return RedirectToAction(nameof(FollowUp), new { sessionId });
    }

    public async Task<IActionResult> Review(int sessionId, CancellationToken ct)
    {
        var session = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (session == null) return NotFound();
        var user = await _users.GetByIdAsync(session.UserId, ct);
        return View(new ReviewViewModel { SessionId = sessionId, Responses = session.UserResponses.ToList(), Age = user?.Age, PreExistingConditions = user?.PreExistingConditions });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int sessionId, int? age, string? preExistingConditions, CancellationToken ct)
    {
        var result = await _submission.SubmitAndGetRecommendationsAsync(sessionId, age, preExistingConditions, ct);
        if (result == null) return RedirectToAction(nameof(Review), new { sessionId });
        return RedirectToAction("Index", "Results", new { sessionId });
    }

    public class ResponseItem { public int QuestionId { get; set; } public string Value { get; set; } = string.Empty; }
}
