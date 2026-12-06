using System.Globalization;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Doctor;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Areas.Doctor.Controllers;

[Area("Doctor")]
[RequireDoctor]
public class PatientsController : Controller
{
    private readonly AppDbContext _db;
    private readonly IUserSessionRepository _sessions;
    private readonly DoctorConsultService _consult;
    private readonly ActivityLogService _activityLog;
    private readonly AssessmentCatalog _catalog;

    public PatientsController(
        AppDbContext db,
        IUserSessionRepository sessions,
        DoctorConsultService consult,
        ActivityLogService activityLog,
        AssessmentCatalog catalog)
    {
        _db = db;
        _sessions = sessions;
        _consult = consult;
        _activityLog = activityLog;
        _catalog = catalog;
    }

    public async Task<IActionResult> Review(int patientId, bool edit = false, CancellationToken ct = default)
    {
        ViewData["Title"] = "Review recommendation";
        ViewData["DoctorNav"] = "dashboard";

        var doctorId = HttpContext.Session.GetCurrentUserId();
        if (!doctorId.HasValue) return RedirectToAction("Login", "Account", new { area = "" });

        if (!await _consult.IsPatientAssignedAsync(doctorId.Value, patientId, ct))
            return Forbid();

        var assignment = await _db.DoctorPatients.AsNoTracking()
            .Include(dp => dp.Patient)
            .FirstAsync(dp => dp.DoctorUserId == doctorId.Value && dp.PatientUserId == patientId, ct);

        var sessionId = assignment.LastConsultSessionId;
        if (!sessionId.HasValue)
        {
            TempData["Error"] = "No consultation session is linked for this patient.";
            return RedirectToAction("Index", "Dashboard");
        }

        var session = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId.Value, ct);
        if (session == null || !session.IsSubmitted)
        {
            TempData["Error"] = "No completed assessment is available for review.";
            return RedirectToAction("Index", "Dashboard");
        }

        var tests = await _db.MedicalTests.AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);

        var existingReview = await _consult.GetReviewForSessionAsync(sessionId.Value, ct);
        var features = session.SessionSymptoms?
            .Select(s => s.Symptom.MlFeatureName)
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Cast<string>()
            ?? Enumerable.Empty<string>();
        var redFlags = _catalog.Match(features).Select(f => f.MessageEn).Where(m => !string.IsNullOrWhiteSpace(m)).ToList();

        var isEditMode = existingReview == null || edit;

        return View(new DoctorReviewViewModel
        {
            PatientId = patientId,
            PatientName = assignment.Patient.Name,
            PatientAge = session.AssessmentAge ?? assignment.Patient.Age,
            PatientGender = session.AssessmentGender ?? assignment.Patient.Gender,
            SessionId = sessionId.Value,
            Session = session,
            RecommendationEngine = FormatModelLabel(session.SeverityResult?.ModelVersion),
            SeverityAdviceText = session.SeverityResult != null
                ? SeverityAdvice.For(session.SeverityResult.SeverityLevel)
                : null,
            RedFlagMessages = redFlags,
            AvailableTests = tests,
            ExistingReview = existingReview,
            IsEditMode = isEditMode
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveReview(DoctorSaveReviewModel model, CancellationToken ct)
    {
        var doctorId = HttpContext.Session.GetCurrentUserId();
        if (!doctorId.HasValue) return RedirectToAction("Login", "Account", new { area = "" });

        var decisions = new List<DoctorTestDecisionInput>();

        foreach (var t in model.Tests)
        {
            if (!Enum.TryParse<DoctorTestDecisionType>(t.Decision, true, out var decision))
                decision = DoctorTestDecisionType.Confirmed;

            decisions.Add(new DoctorTestDecisionInput
            {
                RecommendedTestId = t.RecommendedTestId,
                MedicalTestId = t.MedicalTestId,
                Decision = decision,
                Comment = t.Comment
            });
        }

        foreach (var added in model.AddedTests.Where(a => a.MedicalTestId > 0))
        {
            decisions.Add(new DoctorTestDecisionInput
            {
                MedicalTestId = added.MedicalTestId,
                Decision = DoctorTestDecisionType.Added,
                Comment = added.Comment
            });
        }

        var (success, message) = await _consult.SaveReviewAsync(
            doctorId.Value,
            model.PatientId,
            model.SessionId,
            model.ClinicalNotes,
            model.HealthAdvice,
            decisions,
            ct);

        if (!success)
        {
            TempData["Error"] = message;
            return RedirectToAction(nameof(Review), new { patientId = model.PatientId });
        }

        await _activityLog.LogUserAsync(doctorId.Value, "DoctorReviewSaved", model.SessionId, message, ct);
        TempData["Success"] = message;
        return RedirectToAction("Index", "Dashboard");
    }

    public async Task<IActionResult> History(int patientId, CancellationToken ct)
    {
        ViewData["Title"] = "Patient history";
        ViewData["DoctorNav"] = "dashboard";

        var doctorId = HttpContext.Session.GetCurrentUserId();
        if (!doctorId.HasValue) return RedirectToAction("Login", "Account", new { area = "" });

        if (!await _consult.IsPatientAssignedAsync(doctorId.Value, patientId, ct))
            return Forbid();

        var patient = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == patientId, ct);

        var sessions = await _db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == patientId && s.IsSubmitted)
            .Include(s => s.SeverityResult)!.ThenInclude(sr => sr!.RecommendedTests)
            .OrderByDescending(s => s.SubmittedAt ?? s.StartedAt)
            .ToListAsync(ct);

        var reviewedSessionIds = await _db.DoctorSessionReviews.AsNoTracking()
            .Where(r => sessions.Select(s => s.Id).Contains(r.SessionId))
            .Select(r => r.SessionId)
            .ToListAsync(ct);

        var rows = sessions.Select(s => new DoctorHistoryRowVm
        {
            SessionId = s.Id,
            SubmittedAtUtc = s.SubmittedAt ?? s.StartedAt,
            Severity = s.SeverityResult != null ? s.SeverityResult.SeverityLevel.ToString() : "—",
            RecommendationCount = s.SeverityResult?.RecommendedTests.Count ?? 0,
            HasDoctorReview = reviewedSessionIds.Contains(s.Id)
        }).ToList();

        return View(new DoctorHistoryViewModel
        {
            PatientId = patientId,
            PatientName = patient.Name,
            Sessions = rows
        });
    }

    private static string FormatModelLabel(string? modelVersion) =>
        string.IsNullOrWhiteSpace(modelVersion) ? "ML model" : $"ML model ({modelVersion.Trim()})";
}
