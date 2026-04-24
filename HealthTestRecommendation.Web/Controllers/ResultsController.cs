using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
public class ResultsController : Controller
{
    private readonly IUserSessionRepository _sessions;
    private readonly PatientReportPdfGenerator _pdf;
    private readonly ActivityLogService _activityLog;

    public ResultsController(IUserSessionRepository sessions, PatientReportPdfGenerator pdf, ActivityLogService activityLog)
    {
        _sessions = sessions;
        _pdf = pdf;
        _activityLog = activityLog;
    }

    public async Task<IActionResult> Index(int sessionId, CancellationToken ct)
    {
        ViewData["Title"] = "Recommendations";
        ViewData["PatientNav"] = "history";

        var s = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (s == null) return NotFound();
        if (s.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();
        await _activityLog.LogUserAsync(s.UserId, "ViewedResults", sessionId, "User viewed recommendation results", ct);
        return View(s);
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
