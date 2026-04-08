using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Filters;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class MedicalTestsController : Controller
{
    private readonly IMedicalTestRepository _repo;
    public MedicalTestsController(IMedicalTestRepository repo) => _repo = repo;
    public async Task<IActionResult> Index(CancellationToken ct) => View(await _repo.GetAllAsync(ct));
    public IActionResult Create() => View("Edit", new MedicalTest { IsActive = true });
    public async Task<IActionResult> Edit(int id, CancellationToken ct) => View(await _repo.GetByIdAsync(id, ct));
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(MedicalTest model, CancellationToken ct)
    {
        if (model.Id == 0) await _repo.AddAsync(model, ct);
        else { var e = await _repo.GetByIdAsync(model.Id, ct); if (e == null) return NotFound(); e.Name = model.Name; e.Description = model.Description; e.Category = model.Category; e.IsActive = model.IsActive; await _repo.UpdateAsync(e, ct); }
        return RedirectToAction(nameof(Index));
    }
}
