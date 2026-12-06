using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Admin;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class MedicalTestsController : Controller
{
    private readonly IMedicalTestRepository _repo;
    private readonly ActivityLogService _activityLog;

    public MedicalTestsController(IMedicalTestRepository repo, ActivityLogService activityLog)
    {
        _repo = repo;
        _activityLog = activityLog;
    }

    public async Task<IActionResult> Index(string? search, int page = 1, CancellationToken ct = default)
    {
        ViewData["Title"] = "Medical Tests";
        ViewData["AdminNav"] = "medicaltests";

        page = Math.Max(1, page);
        const int pageSize = 20;
        var all = await _repo.GetAllAsync(ct);
        IEnumerable<MedicalTest> filtered = all;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            filtered = all.Where(t =>
                t.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (t.Description?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (t.Category?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var list = filtered.OrderBy(t => t.Name).ToList();
        var total = list.Count;
        var pageItems = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return View(new MedicalTestsIndexViewModel
        {
            Search = search,
            Page = page,
            PageSize = pageSize,
            TotalCount = total,
            Tests = pageItems
        });
    }

    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        ViewData["Title"] = "Edit Test";
        ViewData["AdminNav"] = "medicaltests";
        var test = await _repo.GetByIdAsync(id, ct);
        if (test == null) return NotFound();
        return View(test);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(MedicalTest model, CancellationToken ct)
    {
        if (model.Id == 0) return BadRequest();

        var existing = await _repo.GetByIdAsync(model.Id, ct);
        if (existing == null) return NotFound();

        existing.Description = model.Description;
        await _repo.UpdateAsync(existing, ct);

        var adminId = HttpContext.Session.GetCurrentUserId();
        if (adminId.HasValue)
            await _activityLog.LogAdminAsync(adminId.Value, "Update", "MedicalTest", existing.Id.ToString(), existing.Name, ct);

        TempData["Success"] = $"Description updated for “{existing.Name}”.";
        return RedirectToAction(nameof(Index));
    }
}
