using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Core.Interfaces;
using HealthTestRecommendation.Web.Filters;
using Microsoft.AspNetCore.Mvc;

namespace HealthTestRecommendation.Web.Areas.Admin.Controllers;

[Area("Admin")]
[RequireAdmin]
public class SymptomsController : Controller
{
    private readonly ISymptomRepository _repo;
    public SymptomsController(ISymptomRepository repo) => _repo = repo;
    public async Task<IActionResult> Index(CancellationToken ct) => View(await _repo.GetAllAsync(ct));
    public IActionResult Create() => View("Edit", new Symptom { IsActive = true });
    public async Task<IActionResult> Edit(int id, CancellationToken ct) => View(await _repo.GetByIdAsync(id, ct));
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Symptom model, CancellationToken ct)
    {
        if (model.Id == 0) await _repo.AddAsync(model, ct);
        else { var e = await _repo.GetByIdAsync(model.Id, ct); if (e == null) return NotFound(); e.Name = model.Name; e.Category = model.Category; e.IsActive = model.IsActive; e.DisplayOrder = model.DisplayOrder; await _repo.UpdateAsync(e, ct); }
        return RedirectToAction(nameof(Index));
    }
}
