using System.Globalization;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Models.Admin;
using HealthTestRecommendation.Web.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class UserLogsController : Controller
{
    private readonly AppDbContext _db;
    public UserLogsController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(string? search, string? logType, CancellationToken ct)
    {
        ViewData["Title"] = "User Logs";
        ViewData["AdminNav"] = "userlogs";

        var adminRows = await (from l in _db.AdminLogs.AsNoTracking()
                               join u in _db.Users.AsNoTracking() on l.AdminUserId equals u.Id into users
                               from u in users.DefaultIfEmpty()
                               orderby l.Timestamp descending
                               select new UserLogRowViewModel
                               {
                                   Type = "Admin",
                                   Actor = u != null ? $"{u.Name} (Admin)" : $"Admin #{l.AdminUserId}",
                                   Action = l.Action,
                                   Module = string.IsNullOrWhiteSpace(l.EntityType) ? "Admin" : l.EntityType,
                                   Details = l.Details,
                                   Timestamp = FormatUtc(l.Timestamp),
                                   OccurredAtUtc = l.Timestamp,
                               }).Take(500).ToListAsync(ct);

        var userRows = await (from a in _db.SystemActivities.AsNoTracking()
                              join u in _db.Users.AsNoTracking() on a.UserId equals u.Id into users
                              from u in users.DefaultIfEmpty()
                              orderby a.Timestamp descending
                              select new UserLogRowViewModel
                              {
                                  Type = "User",
                                  Actor = a.UserId.HasValue
                                      ? (u != null ? $"{u.Name} ({u.Email})" : $"User #{a.UserId}")
                                      : "System",
                                  Action = a.ActionType,
                                  Module = a.SessionId.HasValue ? $"Session #{a.SessionId}" : "General",
                                  Details = a.Details,
                                  Timestamp = FormatUtc(a.Timestamp),
                                  OccurredAtUtc = a.Timestamp,
                              }).Take(1000).ToListAsync(ct);

        var rows = adminRows.Concat(userRows)
            .OrderByDescending(x => x.OccurredAtUtc)
            .AsEnumerable();

        if (!string.IsNullOrWhiteSpace(logType))
            rows = rows.Where(r => r.Type.Equals(logType, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            rows = rows.Where(r =>
                r.Actor.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                r.Action.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                r.Module.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (r.Details?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var model = new UserLogsViewModel
        {
            Search = search,
            LogType = logType,
            Rows = rows.Take(300).ToList(),
        };

        return View(model);
    }

    private static string FormatUtc(DateTime utc)
        => utc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
}
