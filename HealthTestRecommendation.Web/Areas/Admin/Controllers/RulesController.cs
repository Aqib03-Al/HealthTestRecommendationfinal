using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class RulesController : Controller
{
    private readonly AppDbContext _db;
    public RulesController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Recommendation Rules";
        ViewData["AdminNav"] = "rules";
        var rules = await _db.SeverityRules.AsNoTracking().OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
        return View(rules);
    }
}
