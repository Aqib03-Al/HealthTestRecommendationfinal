using System.Globalization;
using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Infrastructure.Data;
using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Infrastructure;
using HealthTestRecommendation.Web.Models.Doctor;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTestRecommendation.Web.Areas.Doctor.Controllers;

[Area("Doctor")]
[RequireDoctor]
public class DashboardController : Controller
{
    private readonly AppDbContext _db;

    public DashboardController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Doctor Dashboard";
        ViewData["DoctorNav"] = "dashboard";

        var doctorId = HttpContext.Session.GetCurrentUserId();
        if (!doctorId.HasValue) return RedirectToAction("Login", "Account", new { area = "" });

        var assignments = await _db.DoctorPatients.AsNoTracking()
            .Where(dp => dp.DoctorUserId == doctorId.Value)
            .Include(dp => dp.Patient)
            .OrderByDescending(dp => dp.AssignedAt)
            .ToListAsync(ct);

        var rows = new List<DoctorPatientRowVm>();
        foreach (var a in assignments)
        {
            var sessionId = a.LastConsultSessionId;
            UserSession? session = null;
            if (sessionId.HasValue)
            {
                session = await _db.UserSessions.AsNoTracking()
                    .Include(s => s.SeverityResult)
                    .FirstOrDefaultAsync(s => s.Id == sessionId.Value, ct);
            }

            var hasReview = sessionId.HasValue &&
                await _db.DoctorSessionReviews.AnyAsync(r => r.SessionId == sessionId.Value, ct);

            var lastAt = session?.SubmittedAt ?? session?.SeverityResult?.CalculatedAt;
            rows.Add(new DoctorPatientRowVm
            {
                PatientId = a.PatientUserId,
                PatientName = a.Patient.Name,
                LastRecommendationAtUtc = lastAt,
                LastRecommendationDisplay = lastAt.HasValue
                    ? lastAt.Value.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture)
                    : "—",
                LatestSeverity = session?.SeverityResult?.SeverityLevel.ToString(),
                IsPendingReview = sessionId.HasValue && !hasReview,
                LastConsultSessionId = sessionId
            });
        }

        return View(new DoctorDashboardViewModel { Patients = rows });
    }
}
