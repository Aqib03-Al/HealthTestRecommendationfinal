using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
public class ResultsController : Controller
{
    private readonly IUserSessionRepository _sessions;
    public ResultsController(IUserSessionRepository sessions) => _sessions = sessions;

    public async Task<IActionResult> Index(int sessionId, CancellationToken ct)
    {
        ViewData["Title"] = "Recommendations";
        ViewData["PatientNav"] = "history";

        var s = await _sessions.GetByIdWithResponsesAndResultAsync(sessionId, ct);
        if (s == null) return NotFound();
        if (s.UserId != HttpContext.Session.GetCurrentUserId()) return Forbid();
        return View(s);
    }
}
