using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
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
        ViewBag.TotalUsers = await _db.Users.CountAsync(ct);
        ViewBag.TotalPatients = await _db.Users.CountAsync(x => x.Role == UserRole.Patient, ct);
        ViewBag.TotalAdmins = await _db.Users.CountAsync(x => x.Role == UserRole.Admin, ct);
        ViewBag.TotalRecommendations = await _db.RecommendedTests.CountAsync(ct);
        ViewBag.TotalSymptoms = await _db.Symptoms.CountAsync(ct);
        ViewBag.TotalTests = await _db.MedicalTests.CountAsync(ct);
        ViewBag.TotalSubmittedSessions = await _db.UserSessions.CountAsync(x => x.IsSubmitted, ct);
        ViewBag.MildCount = await _db.SeverityResults.CountAsync(x => x.SeverityLevel == SeverityLevel.Mild, ct);
        ViewBag.ModerateCount = await _db.SeverityResults.CountAsync(x => x.SeverityLevel == SeverityLevel.Moderate, ct);
        ViewBag.SevereCount = await _db.SeverityResults.CountAsync(x => x.SeverityLevel == SeverityLevel.Severe, ct);
        return View();
    }
}
