using System.Globalization;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Models.Admin;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class DashboardController : Controller
{
    private readonly AppDbContext _db;
    public DashboardController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Dashboard Overview";
        ViewData["AdminNav"] = "dashboard";

        var totalPatients = await _db.Users.CountAsync(x => x.Role == UserRole.Patient, ct);
        var totalRecs = await _db.RecommendedTests.CountAsync(ct);
        var inactiveRules = await _db.SeverityRules.CountAsync(x => !x.IsActive, ct);

        var today = DateTime.UtcNow.Date;
        var diff = ((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        var monday = today.AddDays(-diff);
        var weekEnd = monday.AddDays(7);

        var weekLabels = new List<string>(7);
        for (var i = 0; i < 7; i++)
        {
            var d = monday.AddDays(i);
            weekLabels.Add(d.ToString("ddd", CultureInfo.InvariantCulture)[..3].ToUpperInvariant());
        }

        var weekCounts = await BuildWeeklyRecommendationCountsAsync(monday, weekEnd, ct);

        var topTuples = await _db.RecommendedTests.AsNoTracking()
            .GroupBy(r => r.MedicalTest.Name)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(4)
            .ToListAsync(ct);

        var topRows = BuildTopTestsFromDb(topTuples.Select(x => (x.Name, x.Count)).ToList());

        var activities = await TryBuildActivityFeedAsync(ct);

        var model = new AdminDashboardViewModel
        {
            TotalPatients = totalPatients,
            TotalPatientsFormatted = totalPatients.ToString("N0", CultureInfo.InvariantCulture),
            TotalTestsConducted = totalRecs,
            TotalTestsFormatted = totalRecs.ToString("N0", CultureInfo.InvariantCulture),
            PendingRuleUpdates = inactiveRules,
            HasPendingInactiveRules = inactiveRules > 0,
            WeekDayLabels = weekLabels,
            WeeklyScreenings = weekCounts,
            TopRecommendedTests = topRows,
            HasTopTests = topRows.Count > 0,
            RecentActivity = activities,
            HasActivityFeed = activities.Count > 0,
            PatientTrendLabel = await BuildPatientTrendLabelAsync(ct),
            TestsTrendLabel = await BuildTestsTrendLabelAsync(ct),
            SystemUptimeLabel = "Coming soon — live uptime & health checks are not wired yet.",
            SearchAndFiltersComingSoon = true,
            SystemTelemetryComingSoon = true,
            WeeklyRangeFilterComingSoon = true,
        };

        return View(model);
    }

    private async Task<List<int>> BuildWeeklyRecommendationCountsAsync(DateTime weekStartUtc, DateTime weekEndExclusiveUtc, CancellationToken ct)
    {
        var rows = await _db.RecommendedTests.AsNoTracking()
            .Where(r => r.SeverityResult != null
                        && r.SeverityResult.CalculatedAt >= weekStartUtc
                        && r.SeverityResult.CalculatedAt < weekEndExclusiveUtc)
            .GroupBy(r => r.SeverityResult!.CalculatedAt.Date)
            .Select(g => new { Day = g.Key, C = g.Count() })
            .ToListAsync(ct);

        var dict = rows.ToDictionary(x => x.Day, x => x.C);
        var counts = new List<int>(7);
        for (var i = 0; i < 7; i++)
        {
            var d = weekStartUtc.AddDays(i);
            counts.Add(dict.TryGetValue(d, out var c) ? c : 0);
        }

        return counts;
    }

    private static IReadOnlyList<AdminTopTestRow> BuildTopTestsFromDb(List<(string Name, int Count)> topFromDb)
    {
        if (topFromDb.Count == 0)
            return Array.Empty<AdminTopTestRow>();

        var max = topFromDb.Max(x => x.Count);
        if (max <= 0) return Array.Empty<AdminTopTestRow>();

        return topFromDb
            .Take(4)
            .Select(row => new AdminTopTestRow
            {
                Name = row.Name,
                Count = row.Count,
                Percent = (int)Math.Round(100.0 * row.Count / max),
            })
            .ToList();
    }

    private async Task<string> BuildPatientTrendLabelAsync(CancellationToken ct)
    {
        var startThis = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var startPrev = startThis.AddMonths(-1);
        var thisM = await _db.Users.CountAsync(u => u.Role == UserRole.Patient && u.CreatedAt >= startThis, ct);
        var prevM = await _db.Users.CountAsync(u => u.Role == UserRole.Patient && u.CreatedAt >= startPrev && u.CreatedAt < startThis, ct);
        if (prevM == 0 && thisM == 0)
            return "No new patient registrations this month.";
        if (prevM == 0)
            return $"{thisM} new patient(s) registered this month.";
        var pct = (thisM - prevM) * 100.0 / prevM;
        var sign = pct >= 0 ? "+" : "";
        return $"{sign}{pct:0.#}% vs last month ({thisM} vs {prevM}).";
    }

    private async Task<string> BuildTestsTrendLabelAsync(CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddDays(-30);
        var recent = await _db.RecommendedTests.CountAsync(
            r => r.SeverityResult != null && r.SeverityResult.CalculatedAt >= since, ct);
        if (recent == 0)
            return "No recommendations recorded in the last 30 days.";
        var perDay = recent / 30.0;
        return $"{recent} recommendation row(s) in 30d · ~{perDay:0.#} / day.";
    }

    private async Task<List<AdminActivityRow>> TryBuildActivityFeedAsync(CancellationToken ct)
    {
        var combined = new List<AdminActivityRow>();

        var adminLogs = await (from l in _db.AdminLogs.AsNoTracking()
                join u in _db.Users.AsNoTracking() on l.AdminUserId equals u.Id
                orderby l.Timestamp descending
                select new { l.Action, l.EntityType, l.Timestamp, Name = u.Name })
            .Take(12)
            .ToListAsync(ct);

        foreach (var l in adminLogs)
        {
            combined.Add(new AdminActivityRow
            {
                Actor = $"{l.Name} (Admin)",
                Action = l.Action,
                Module = string.IsNullOrEmpty(l.EntityType) ? "Admin" : l.EntityType,
                ModuleTagClass = TagClassForModule(l.EntityType),
                Timestamp = FormatRelativeUtc(l.Timestamp),
                Status = "Success",
                StatusClass = "adm-status-success",
                OccurredAtUtc = l.Timestamp,
            });
        }

        var sys = await _db.SystemActivities.AsNoTracking()
            .OrderByDescending(a => a.Timestamp)
            .Take(12)
            .ToListAsync(ct);

        foreach (var a in sys)
        {
            var actor = a.UserId.HasValue
                ? $"User #{a.UserId}"
                : "System";
            combined.Add(new AdminActivityRow
            {
                Actor = actor,
                Action = a.ActionType,
                Module = "Activity",
                ModuleTagClass = "adm-tag-database",
                Timestamp = FormatRelativeUtc(a.Timestamp),
                Status = "Info",
                StatusClass = "adm-status-success",
                OccurredAtUtc = a.Timestamp,
            });
        }

        return combined
            .OrderByDescending(x => x.OccurredAtUtc)
            .Take(12)
            .ToList();
    }

    private static string TagClassForModule(string? entityType) => entityType?.ToLowerInvariant() switch
    {
        "symptom" or "symptoms" => "adm-tag-definitions",
        "medicaltest" or "medicaltests" => "adm-tag-recommendations",
        "severityrule" or "severityrules" => "adm-tag-recommendations",
        "user" or "users" => "adm-tag-security",
        _ => "adm-tag-neutral",
    };

    private static string FormatRelativeUtc(DateTime utc)
    {
        var diff = DateTime.UtcNow - utc;
        if (diff.TotalSeconds < 45) return "Just now";
        if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes} min(s) ago";
        if (diff.TotalHours < 24) return $"{(int)diff.TotalHours} hour(s) ago";
        if (diff.TotalDays < 7) return $"{(int)diff.TotalDays} day(s) ago";
        return utc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
    }
}
