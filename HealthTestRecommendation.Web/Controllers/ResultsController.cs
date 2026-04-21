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

    public ResultsController(IUserSessionRepository sessions, PatientReportPdfGenerator pdf)
    {
        _sessions = sessions;
        _pdf = pdf;
    }

    public async Task<IActionResult> Index(int sessionId, CancellationToken ct)
    {
        ViewData["Title"] = "Recommendations";
        ViewData["PatientNav"] = "history";

        var s = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (s == null) return NotFound();
        if (s.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();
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
        return File(bytes, "application/pdf", fileName);
    }
}
