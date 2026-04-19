using System.Globalization;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Patient;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
public class DashboardController : Controller
{
    private readonly IUserRepository _users;
    private readonly AppDbContext _db;

    public DashboardController(IUserRepository users, AppDbContext db)
    {
        _users = users;
        _db = db;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (HttpContext.Session.IsAdmin())
            return RedirectToAction("Index", "Dashboard", new { area = "Admin" });

        ViewData["Title"] = "Dashboard";
        ViewData["PatientNav"] = "dashboard";

        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");
        var user = await _users.GetByIdAsync(userId.Value, ct);
        if (user == null) return RedirectToAction("Login", "Account");

        var submitted = await _db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId.Value && s.IsSubmitted)
            .Include(s => s.SeverityResult)!.ThenInclude(sr => sr!.RecommendedTests).ThenInclude(rt => rt.MedicalTest)
            .OrderByDescending(s => s.SubmittedAt ?? s.StartedAt)
            .ToListAsync(ct);

        var latest = submitted.FirstOrDefault();
        var previous = submitted.Skip(1).FirstOrDefault();

        var inProgress = await _db.UserSessions.CountAsync(
            s => s.UserId == userId.Value && !s.IsSubmitted, ct);

        var pendingRecs = latest?.SeverityResult?.RecommendedTests?.Count ?? 0;

        var (trendDelta, trendUp, hasTrend) = ComputeSeverityTrend(latest?.SeverityResult, previous?.SeverityResult);

        var recRows = new List<PatientRecommendationRowVm>();
        if (latest?.SeverityResult?.RecommendedTests != null)
        {
            var sev = latest.SeverityResult.SeverityLevel;
            foreach (var r in latest.SeverityResult.RecommendedTests.OrderBy(x => x.MedicalTest.Name))
            {
                var (label, cls) = UrgencyFromSeverity(sev);
                recRows.Add(new PatientRecommendationRowVm
                {
                    RecommendedTestId = r.Id,
                    SessionId = latest.Id,
                    TestName = r.MedicalTest.Name,
                    Explanation = r.Explanation,
                    UrgencyLabel = label,
                    UrgencyBadgeClass = cls,
                });
            }
        }

        var lastAt = latest?.SubmittedAt ?? latest?.SeverityResult?.CalculatedAt;
        var model = new PatientDashboardViewModel
        {
            UserName = user.Name,
            AvatarUrl = $"https://ui-avatars.com/api/?name={Uri.EscapeDataString(user.Name)}&background=1e56c4&color=fff&size=128",
            HasLastAssessment = lastAt.HasValue,
            LastAssessmentAtUtc = lastAt,
            LastAssessmentDisplay = lastAt.HasValue
                ? lastAt.Value.ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture)
                : "—",
            LastAssessmentRelative = lastAt.HasValue ? FormatRelativeUtc(lastAt.Value) : "",
            PendingRecommendationCount = pendingRecs,
            InProgressSessionCount = inProgress,
            LatestSubmittedSessionId = latest?.Id,
            CurrentSeverity = latest?.SeverityResult?.SeverityLevel,
            SeverityScorePercent = SeverityToUiPercent(latest?.SeverityResult?.SeverityLevel),
            HasSeverityTrend = hasTrend,
            SeverityTrendDeltaPercent = trendDelta,
            SeverityTrendIsIncrease = trendUp,
            RecentRecommendations = recRows,
        };

        return View(model);
    }

    public async Task<IActionResult> History(CancellationToken ct)
    {
        if (HttpContext.Session.IsAdmin())
            return RedirectToAction("Index", "Dashboard", new { area = "Admin" });

        ViewData["Title"] = "Test History";
        ViewData["PatientNav"] = "history";

        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");

        var sessions = await _db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId.Value && s.IsSubmitted)
            .Include(s => s.SeverityResult)!.ThenInclude(sr => sr!.RecommendedTests)
            .OrderByDescending(s => s.SubmittedAt ?? s.StartedAt)
            .ToListAsync(ct);

        var rows = sessions.Select(s => new PatientHistoryRowVm
        {
            SessionId = s.Id,
            SubmittedAtUtc = s.SubmittedAt ?? s.StartedAt,
            Severity = s.SeverityResult != null ? s.SeverityResult.SeverityLevel.ToString() : "—",
            RecommendationCount = s.SeverityResult?.RecommendedTests.Count ?? 0,
        }).ToList();

        return View(rows);
    }

    public async Task<IActionResult> Profile(CancellationToken ct)
    {
        if (HttpContext.Session.IsAdmin())
            return RedirectToAction("Index", "Dashboard", new { area = "Admin" });

        ViewData["Title"] = "My Profile";
        ViewData["PatientNav"] = "profile";

        var userId = HttpContext.Session.GetCurrentUserId();
        if (!userId.HasValue) return RedirectToAction("Login", "Account");
        var user = await _users.GetByIdAsync(userId.Value, ct);
        if (user == null) return RedirectToAction("Login", "Account");
        return View(user);
    }

    private static int SeverityToUiPercent(SeverityLevel? level) => level switch
    {
        SeverityLevel.Mild => 28,
        SeverityLevel.Moderate => 62,
        SeverityLevel.Severe => 92,
        _ => 0,
    };

    private static (int? delta, bool isIncrease, bool hasTrend) ComputeSeverityTrend(
        SeverityResult? current,
        SeverityResult? prior)
    {
        if (current == null || prior == null) return (null, false, false);
        var c = SeverityToUiPercent(current.SeverityLevel);
        var p = SeverityToUiPercent(prior.SeverityLevel);
        var d = c - p;
        if (d == 0) return (0, false, true);
        return (Math.Abs(d), d > 0, true);
    }

    private static (string label, string css) UrgencyFromSeverity(SeverityLevel level) => level switch
    {
        SeverityLevel.Severe => ("Immediate", "pp-urgency-immediate"),
        SeverityLevel.Moderate => ("High", "pp-urgency-high"),
        _ => ("Standard", "pp-urgency-standard"),
    };

    private static string FormatRelativeUtc(DateTime utc)
    {
        var diff = DateTime.UtcNow - utc;
        if (diff.TotalSeconds < 45) return "Just now";
        if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes} min(s) ago";
        if (diff.TotalHours < 24) return $"{(int)diff.TotalHours} hour(s) ago";
        if (diff.TotalDays < 14) return $"{(int)diff.TotalDays} day(s) ago";
        return $"{(int)diff.TotalDays / 7} week(s) ago";
    }
}
