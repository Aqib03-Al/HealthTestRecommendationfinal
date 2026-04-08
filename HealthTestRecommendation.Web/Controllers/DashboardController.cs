using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
public class DashboardController : Controller
{
    private readonly IUserSessionRepository _sessions;
    private readonly IUserRepository _users;
    private readonly AppDbContext _db;
    public DashboardController(IUserSessionRepository sessions, IUserRepository users, AppDbContext db) { _sessions = sessions; _users = users; _db = db; }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");
        var user = await _users.GetByIdAsync(userId.Value, ct);
        if (user == null) return RedirectToAction("Login", "Account");
        var data = await _sessions.GetByUserIdAsync(userId.Value, ct);

        var submittedIds = data.Where(x => x.IsSubmitted).Select(x => x.Id).ToList();
        var totalRecommendations = submittedIds.Count == 0 ? 0 : await (from rt in _db.RecommendedTests
                                                                        join sr in _db.SeverityResults on rt.SeverityResultId equals sr.Id
                                                                        where submittedIds.Contains(sr.SessionId)
                                                                        select rt.Id).CountAsync(ct);
        ViewBag.TotalSessions = data.Count;
        ViewBag.SubmittedSessions = submittedIds.Count;
        ViewBag.TotalRecommendations = totalRecommendations;
        return View(data);
    }

    public async Task<IActionResult> Profile(CancellationToken ct)
    {
        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");
        var user = await _users.GetByIdAsync(userId.Value, ct);
        if (user == null) return RedirectToAction("Login", "Account");
        return View(user);
    }
}
