using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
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

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Medical Tests";
        ViewData["AdminNav"] = "medicaltests";
        return View(await _repo.GetAllAsync(ct));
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

        return RedirectToAction(nameof(Index));
    }
}
