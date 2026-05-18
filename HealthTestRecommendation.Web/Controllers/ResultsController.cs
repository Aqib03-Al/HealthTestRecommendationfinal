using HealthTestRecommendation.Core.Interfaces;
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
public class ResultsController : Controller
{
    private readonly IUserSessionRepository _sessions;
    private readonly PatientReportPdfGenerator _pdf;
    private readonly ActivityLogService _activityLog;
    private readonly DoctorConsultService _consult;
    private readonly AppDbContext _db;

    public ResultsController(
        IUserSessionRepository sessions,
        PatientReportPdfGenerator pdf,
        ActivityLogService activityLog,
        DoctorConsultService consult,
        AppDbContext db)
    {
        _sessions = sessions;
        _pdf = pdf;
        _activityLog = activityLog;
        _consult = consult;
        _db = db;
    }

    public async Task<IActionResult> Index(int sessionId, CancellationToken ct)
    {
        ViewData["Title"] = "Recommendations";
        ViewData["PatientNav"] = "history";

        var s = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (s == null) return NotFound();
        if (s.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();

        var doctor = await _consult.GetDefaultDoctorAsync(ct);
        var assignment = doctor == null ? null : await _db.DoctorPatients.AsNoTracking()
            .FirstOrDefaultAsync(dp => dp.DoctorUserId == doctor.Id && dp.PatientUserId == s.UserId, ct);

        var review = await _consult.GetReviewForSessionAsync(sessionId, ct);
        var hasPending = assignment != null && review == null && assignment.LastConsultSessionId == sessionId;

        await _activityLog.LogUserAsync(s.UserId, "ViewedResults", sessionId, "User viewed recommendation results", ct);
        return View(new ResultsPageViewModel
        {
            Session = s,
            DoctorReview = review,
            IsAssignedToDoctor = assignment != null,
            HasPendingDoctorReview = hasPending,
            AssignedDoctorName = doctor?.Name
        });
    }

    public async Task<IActionResult> DownloadReport(int sessionId, CancellationToken ct)
    {
        var s = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (s == null) return NotFound();
        if (s.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();

        var bytes = _pdf.Generate(s);
        var safeDate = (s.SubmittedAt ?? s.StartedAt).ToLocalTime().ToString("yyyy-MM-dd");
        var fileName = $"PredictHealth-report-{sessionId}-{safeDate}.pdf";
        await _activityLog.LogUserAsync(s.UserId, "DownloadedReport", sessionId, fileName, ct);
        return File(bytes, "application/pdf", fileName);
    }
}
