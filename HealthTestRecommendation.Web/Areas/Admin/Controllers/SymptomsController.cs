using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class SymptomsController : Controller
{
    private readonly ISymptomRepository _repo;
    private readonly ActivityLogService _activityLog;
    public SymptomsController(ISymptomRepository repo, ActivityLogService activityLog) { _repo = repo; _activityLog = activityLog; }
    public async Task<IActionResult> Index(CancellationToken ct) => View(await _repo.GetAllAsync(ct));
    public IActionResult Create() => View("Edit", new Symptom { IsActive = true });
    public async Task<IActionResult> Edit(int id, CancellationToken ct) => View(await _repo.GetByIdAsync(id, ct));
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Symptom model, CancellationToken ct)
    {
        var adminId = HttpContext.Session.GetCurrentUserId();
        if (model.Id == 0)
        {
            var created = await _repo.AddAsync(model, ct);
            if (adminId.HasValue)
                await _activityLog.LogAdminAsync(adminId.Value, "Create", "Symptom", created.Id.ToString(), created.Name, ct);
        }
        else
        {
            var e = await _repo.GetByIdAsync(model.Id, ct);
            if (e == null) return NotFound();
            e.Name = model.Name; e.Category = model.Category; e.IsActive = model.IsActive; e.DisplayOrder = model.DisplayOrder;
            await _repo.UpdateAsync(e, ct);
            if (adminId.HasValue)
                await _activityLog.LogAdminAsync(adminId.Value, "Update", "Symptom", e.Id.ToString(), e.Name, ct);
        }
        return RedirectToAction(nameof(Index));
    }
}
