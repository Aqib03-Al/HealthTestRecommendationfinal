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
public class UserLogsController : Controller
{
    private readonly AppDbContext _db;
    public UserLogsController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(string? search, string? logType, int page = 1, CancellationToken ct = default)
    {
        ViewData["Title"] = "User Logs";
        ViewData["AdminNav"] = "userlogs";
        page = Math.Max(1, page);
        const int pageSize = 50;

        var adminRaw = await (from l in _db.AdminLogs.AsNoTracking()
                              join u in _db.Users.AsNoTracking() on l.AdminUserId equals u.Id into users
                              from u in users.DefaultIfEmpty()
                              orderby l.Timestamp descending
                              select new
                              {
                                  l.Action,
                                  l.EntityType,
                                  l.Details,
                                  l.Timestamp,
                                  l.AdminUserId,
                                  Name = u != null ? u.Name : null
                              }).Take(500).ToListAsync(ct);

        var adminRows = adminRaw.Select(l => new UserLogRowViewModel
        {
            Type = "Admin",
            Actor = !string.IsNullOrWhiteSpace(l.Name) ? $"{l.Name} (Admin)" : $"Admin #{l.AdminUserId}",
            Action = l.Action,
            Module = string.IsNullOrWhiteSpace(l.EntityType) ? "Admin" : l.EntityType,
            Details = l.Details,
            Timestamp = FormatUtc(l.Timestamp),
            OccurredAtUtc = l.Timestamp
        });

        var sysRaw = await (from a in _db.SystemActivities.AsNoTracking()
                            join u in _db.Users.AsNoTracking() on a.UserId equals u.Id into users
                            from u in users.DefaultIfEmpty()
                            orderby a.Timestamp descending
                            select new
                            {
                                a.ActionType,
                                a.Details,
                                a.Timestamp,
                                a.UserId,
                                a.SessionId,
                                Name = u != null ? u.Name : null,
                                Role = u != null ? (UserRole?)u.Role : null
                            }).Take(1000).ToListAsync(ct);

        var systemRows = sysRaw.Select(a => new UserLogRowViewModel
        {
            Type = "System",
            Actor = a.UserId.HasValue
                ? (!string.IsNullOrWhiteSpace(a.Name)
                    ? $"{a.Name} ({a.Role?.ToString() ?? "User"})"
                    : $"User #{a.UserId}")
                : "System",
            Action = a.ActionType,
            Module = a.SessionId.HasValue ? $"Session #{a.SessionId}" : "Activity",
            Details = a.Details,
            Timestamp = FormatUtc(a.Timestamp),
            OccurredAtUtc = a.Timestamp
        });

        IEnumerable<UserLogRowViewModel> rows = adminRows.Concat(systemRows)
            .OrderByDescending(x => x.OccurredAtUtc);

        if (!string.IsNullOrWhiteSpace(logType) &&
            !logType.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            rows = rows.Where(r => r.Type.Equals(logType, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            rows = rows.Where(r =>
                r.Actor.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                r.Action.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                r.Module.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (r.Details?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var list = rows.ToList();
        var total = list.Count;
        var pageRows = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return View(new UserLogsViewModel
        {
            Search = search,
            LogType = logType,
            Page = page,
            PageSize = pageSize,
            TotalCount = total,
            Rows = pageRows
        });
    }

    private static string FormatUtc(DateTime utc)
    {
        var asUtc = utc.Kind switch
        {
            DateTimeKind.Utc => utc,
            DateTimeKind.Local => utc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
        };
        // Pakistan Standard Time = UTC+5 (no DST)
        var pkt = asUtc.AddHours(5);
        return pkt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " PKT";
    }
}
