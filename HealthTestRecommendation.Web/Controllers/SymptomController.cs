using HealthTestRecommendation.Application.Services;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Symptom;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
[RequirePatient]
public class SymptomController : Controller
{
    private readonly ISymptomRepository _symptoms;
    private readonly IQuestionRepository _questions;
    private readonly IUserSessionRepository _sessions;
    private readonly SymptomSubmissionService _submission;
    private readonly IUserRepository _users;
    private readonly AppDbContext _db;
    private readonly ActivityLogService _activityLog;
    public SymptomController(ISymptomRepository symptoms, IQuestionRepository questions, IUserSessionRepository sessions, SymptomSubmissionService submission, IUserRepository users, AppDbContext db, ActivityLogService activityLog)
    { _symptoms = symptoms; _questions = questions; _sessions = sessions; _submission = submission; _users = users; _db = db; _activityLog = activityLog; }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["PatientNav"] = "symptoms";
        ViewData["Title"] = "Assessment chat";
        SetChatUserDisplayNames();
        return View(await _symptoms.GetAllActiveAsync(ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> StartSession(int[] symptomIds, CancellationToken ct)
    {
        if (symptomIds == null || symptomIds.Length == 0) { TempData["Error"] = "Please select at least one symptom."; return RedirectToAction(nameof(Index)); }
        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");
        var session = await _sessions.AddAsync(new UserSession { UserId = userId.Value, SelectedSymptomIds = string.Join(",", symptomIds) }, ct);
        await _activityLog.LogUserAsync(userId.Value, "AssessmentStarted", session.Id, $"SelectedSymptoms={symptomIds.Length}", ct);
        return RedirectToAction(nameof(FollowUp), new { sessionId = session.Id });
    }

    public async Task<IActionResult> FollowUp(int sessionId, CancellationToken ct)
    {
        var session = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (session == null) return NotFound();
        if (session.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();
        var ordered = await GetOrderedQuestionsForSessionAsync(session, ct);
        var answered = session.UserResponses.Select(x => x.QuestionId).ToHashSet();
        var pending = ordered.Where(x => !answered.Contains(x.Id)).ToList();
        if (pending.Count == 0) return RedirectToAction(nameof(Review), new { sessionId });

        var current = pending[0];
        var symptom = await _symptoms.GetByIdAsync(current.SymptomId, ct);
        var transcript = new List<ChatLineVm>();
        foreach (var q in ordered)
        {
            if (!answered.Contains(q.Id)) break;
            var resp = session.UserResponses.FirstOrDefault(r => r.QuestionId == q.Id);
            if (resp == null) break;
            transcript.Add(new ChatLineVm { IsAssistant = true, Body = q.QuestionText });
            transcript.Add(new ChatLineVm { IsAssistant = false, Body = resp.Value });
        }

        ViewData["PatientNav"] = "symptoms";
        ViewData["Title"] = "Assessment chat";
        SetChatUserDisplayNames();
        return View(new FollowUpViewModel
        {
            SessionId = sessionId,
            CurrentQuestion = current,
            CurrentSymptomName = symptom?.Name ?? "Symptom",
            Transcript = transcript,
            StepNumber = answered.Count + 1,
            TotalSteps = ordered.Count,
            ChoiceOptions = QuestionUiHelper.GetOptionsForQuestion(current)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveResponses(int sessionId, int questionId, string? value, CancellationToken ct)
    {
        var session = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (session == null) return NotFound();
        if (session.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();

        var ordered = await GetOrderedQuestionsForSessionAsync(session, ct);
        var answeredIds = session.UserResponses.Select(x => x.QuestionId).ToHashSet();
        var pending = ordered.Where(x => !answeredIds.Contains(x.Id)).ToList();
        if (pending.Count == 0 || pending[0].Id != questionId)
        {
            TempData["Error"] = "That step is no longer active. Please continue from the latest question.";
            return RedirectToAction(nameof(FollowUp), new { sessionId });
        }

        if (answeredIds.Contains(questionId))
            return RedirectToAction(nameof(FollowUp), new { sessionId });

        var trimmed = (value ?? "").Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            TempData["Error"] = "Please answer before continuing.";
            return RedirectToAction(nameof(FollowUp), new { sessionId });
        }

        var qEntity = await _db.Questions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == questionId, ct);
        if (qEntity == null) return NotFound();

        _db.UserResponses.Add(new UserResponse { SessionId = sessionId, QuestionId = qEntity.Id, SymptomId = qEntity.SymptomId, Value = trimmed });
        await _db.SaveChangesAsync(ct);
        await _activityLog.LogUserAsync(session.UserId, "QuestionAnswered", sessionId, $"QuestionId={questionId}", ct);
        return RedirectToAction(nameof(FollowUp), new { sessionId });
    }

    /// <summary>Sets ViewData keys UserFirstName and UserFullName from session (set at login).</summary>
    private void SetChatUserDisplayNames()
    {
        var full = HttpContext.Session.GetCurrentUserName();
        ViewData["UserFullName"] = full;
        if (string.IsNullOrWhiteSpace(full))
        {
            ViewData["UserFirstName"] = null;
            return;
        }
        var parts = full.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        ViewData["UserFirstName"] = parts.Length > 0 ? parts[0] : full;
    }

    private async Task<List<Question>> GetOrderedQuestionsForSessionAsync(UserSession session, CancellationToken ct)
    {
        var selected = (session.SelectedSymptomIds ?? "").Split(',').Select(s => int.TryParse(s, out var v) ? v : 0).Where(v => v > 0).Distinct().ToList();
        var list = new List<Question>();
        foreach (var sid in selected)
            list.AddRange(await _questions.GetBySymptomIdAsync(sid, ct));
        return list;
    }

    public async Task<IActionResult> Review(int sessionId, CancellationToken ct)
    {
        var session = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (session == null) return NotFound();
        if (session.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();
        var user = await _users.GetByIdAsync(session.UserId, ct);
        ViewData["PatientNav"] = "symptoms";
        ViewData["Title"] = "Review assessment";
        SetChatUserDisplayNames();
        return View(new ReviewViewModel
        {
            SessionId = sessionId,
            Responses = session.UserResponses.ToList(),
            Age = user?.Age,
            Gender = user?.Gender,
            PreExistingConditions = user?.PreExistingConditions
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int sessionId, int? age, string? preExistingConditions, string? gender, CancellationToken ct)
    {
        var session = await _sessions.GetByIdAsync(sessionId, ct);
        if (session == null) return NotFound();
        if (session.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();
        if (session.IsSubmitted) return RedirectToAction("Index", "Results", new { sessionId });

        var user = await _users.GetByIdAsync(session.UserId, ct);
        var genderToUse = string.IsNullOrWhiteSpace(user?.Gender) ? gender : user.Gender;
        if (string.IsNullOrWhiteSpace(genderToUse))
        {
            TempData["Error"] = "Please select Male or Female.";
            return RedirectToAction(nameof(Review), new { sessionId });
        }

        try
        {
            var result = await _submission.SubmitAndGetRecommendationsAsync(sessionId, age ?? user?.Age, preExistingConditions, genderToUse, ct);
            if (result == null) return RedirectToAction(nameof(Review), new { sessionId });
            await _activityLog.LogUserAsync(session.UserId, "AssessmentSubmitted", sessionId, "Assessment submitted for recommendations", ct);
            return RedirectToAction("Index", "Results", new { sessionId });
        }
        catch (MlServiceUnavailableException)
        {
            TempData["Error"] = "The analysis service is currently unavailable. Please try again.";
            return RedirectToAction(nameof(Review), new { sessionId });
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Review), new { sessionId });
        }
        catch (ArgumentException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Review), new { sessionId });
        }
    }
}
