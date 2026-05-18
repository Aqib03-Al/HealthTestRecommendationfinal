using System.Globalization;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Patient;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
[RequirePatient]
public class ConsultController : Controller
{
    private readonly DoctorConsultService _consult;
    private readonly AppDbContext _db;
    private readonly ActivityLogService _activityLog;

    public ConsultController(DoctorConsultService consult, AppDbContext db, ActivityLogService activityLog)
    {
        _consult = consult;
        _db = db;
        _activityLog = activityLog;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct = default)
    {
        ViewData["Title"] = "Doctor consultation";
        ViewData["PatientNav"] = "consult";

        var patientId = HttpContext.Session.GetCurrentUserId();
        if (!patientId.HasValue) return RedirectToAction("Login", "Account");

        var model = await BuildConsultPageAsync(patientId.Value, ct);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Doctor(int sessionId, string? returnUrl = null, CancellationToken ct = default)
    {
        var patientId = HttpContext.Session.GetCurrentUserId();
        if (!patientId.HasValue) return RedirectToAction("Login", "Account");

        var (success, message) = await _consult.RequestConsultAsync(patientId.Value, sessionId, ct);
        if (success)
        {
            await _activityLog.LogUserAsync(patientId.Value, "ConsultRequested", sessionId, message, ct);
            TempData["Success"] = message;
            return RedirectToAction(nameof(Index));
        }

        TempData["Error"] = message;
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DoctorFromDashboard(CancellationToken ct = default)
    {
        var patientId = HttpContext.Session.GetCurrentUserId();
        if (!patientId.HasValue) return RedirectToAction("Login", "Account");

        var latestSessionId = await _db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == patientId.Value && s.IsSubmitted)
            .OrderByDescending(s => s.SubmittedAt ?? s.StartedAt)
            .Select(s => s.Id)
            .FirstOrDefaultAsync(ct);

        if (latestSessionId == 0)
        {
            TempData["Error"] = "Please complete a symptom assessment before consulting a doctor.";
            return RedirectToAction(nameof(Index));
        }

        var (success, message) = await _consult.RequestConsultAsync(patientId.Value, latestSessionId, ct);
        if (success)
        {
            await _activityLog.LogUserAsync(patientId.Value, "ConsultRequested", latestSessionId, message, ct);
            TempData["Success"] = message;
        }
        else
        {
            TempData["Error"] = message;
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<PatientConsultPageViewModel> BuildConsultPageAsync(int patientId, CancellationToken ct)
    {
        try
        {
            return await BuildConsultPageCoreAsync(patientId, ct);
        }
        catch (Exception ex) when (ex.Message.Contains("DoctorPatients", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("DoctorSessionReviews", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("Invalid object name", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Doctor module database tables are missing. Stop the app, delete the HealthTestRecommendation database in SQL Server Object Explorer, then run the project again.",
                ex);
        }
    }

    private async Task<PatientConsultPageViewModel> BuildConsultPageCoreAsync(int patientId, CancellationToken ct)
    {
        var sessions = await _db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == patientId && s.IsSubmitted)
            .Include(s => s.SeverityResult)
            .OrderByDescending(s => s.SubmittedAt ?? s.StartedAt)
            .ToListAsync(ct);

        var assignment = await _consult.GetPatientAssignmentAsync(patientId, ct);
        var reviewedSessionIds = await _db.DoctorSessionReviews.AsNoTracking()
            .Where(r => sessions.Select(s => s.Id).Contains(r.SessionId))
            .Select(r => r.SessionId)
            .ToListAsync(ct);

        var sessionOptions = sessions.Select(s => new PatientConsultSessionOptionVm
        {
            SessionId = s.Id,
            Label = (s.SubmittedAt ?? s.StartedAt).ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture),
            Severity = s.SeverityResult?.SeverityLevel.ToString() ?? "—",
            IsCurrentConsult = assignment?.LastConsultSessionId == s.Id,
            HasDoctorReview = reviewedSessionIds.Contains(s.Id)
        }).ToList();

        var vm = new PatientConsultPageViewModel
        {
            SubmittedSessions = sessionOptions,
            HasSubmittedSessions = sessions.Count > 0
        };

        if (sessions.Count == 0)
        {
            vm.Status = PatientConsultStatusKind.NoAssessment;
            vm.StatusLabel = "Complete an assessment first";
            vm.StatusBadgeClass = "pp-consult-badge-neutral";
            return vm;
        }

        if (assignment == null)
        {
            vm.Status = PatientConsultStatusKind.ReadyToConsult;
            vm.StatusLabel = "Ready to request consultation";
            vm.StatusBadgeClass = "pp-consult-badge-ready";
            return vm;
        }

        vm.DoctorName = assignment.Doctor?.Name;
        vm.AssignedAtUtc = assignment.AssignedAt;
        vm.AssignedAtDisplay = assignment.AssignedAt.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture);
        vm.ActiveSessionId = assignment.LastConsultSessionId;

        var activeSession = sessions.FirstOrDefault(s => s.Id == assignment.LastConsultSessionId)
            ?? sessions.First();
        vm.ActiveSessionId = activeSession.Id;
        vm.ActiveSessionDateDisplay = (activeSession.SubmittedAt ?? activeSession.StartedAt)
            .ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        vm.ActiveSessionSeverity = activeSession.SeverityResult?.SeverityLevel.ToString();

        var review = await _consult.GetReviewForSessionAsync(activeSession.Id, ct);
        if (review != null)
        {
            vm.Status = PatientConsultStatusKind.Reviewed;
            vm.StatusLabel = "Review complete";
            vm.StatusBadgeClass = "pp-consult-badge-done";
            vm.DoctorReview = review;
            vm.ApprovedTests = review.TestDecisions
                .Where(d => d.Decision is DoctorTestDecisionType.Confirmed or DoctorTestDecisionType.Added)
                .ToList();
        }
        else
        {
            vm.Status = PatientConsultStatusKind.PendingReview;
            vm.StatusLabel = "Waiting for doctor review";
            vm.StatusBadgeClass = "pp-consult-badge-pending";
        }

        return vm;
    }
}
