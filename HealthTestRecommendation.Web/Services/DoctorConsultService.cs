using HealthTestRecommendation.Core.Entities;
using HealthTestRecommendation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HealthTestRecommendation.Web.Services;

public class DoctorConsultService
{
    public const string RecommendationEngineLabel = "JSON Rules Engine";

    private readonly AppDbContext _db;
    private readonly DoctorModuleOptions _options;

    public DoctorConsultService(AppDbContext db, IOptions<DoctorModuleOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<User?> GetDefaultDoctorAsync(CancellationToken ct = default)
    {
        return await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == _options.DefaultDoctorEmail && u.Role == UserRole.Doctor, ct);
    }

    public async Task<(bool Success, string Message)> RequestConsultAsync(int patientId, int sessionId, CancellationToken ct = default)
    {
        var doctor = await _db.Users.FirstOrDefaultAsync(u => u.Email == _options.DefaultDoctorEmail && u.Role == UserRole.Doctor, ct);
        if (doctor == null)
            return (false, "No doctor is available in the system. Please contact support.");

        var session = await _db.UserSessions
            .Include(s => s.SeverityResult)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == patientId, ct);

        if (session == null)
            return (false, "Assessment session not found.");
        if (!session.IsSubmitted || session.SeverityResult == null)
            return (false, "Please complete your symptom assessment before consulting a doctor.");

        var assignment = await _db.DoctorPatients
            .FirstOrDefaultAsync(dp => dp.DoctorUserId == doctor.Id && dp.PatientUserId == patientId, ct);

        if (assignment == null)
        {
            assignment = new DoctorPatient
            {
                DoctorUserId = doctor.Id,
                PatientUserId = patientId,
                AssignedAt = DateTime.UtcNow,
                LastConsultSessionId = sessionId
            };
            _db.DoctorPatients.Add(assignment);
        }
        else
        {
            assignment.LastConsultSessionId = sessionId;
        }

        await _db.SaveChangesAsync(ct);
        return (true, $"Your consultation request has been sent to {doctor.Name}. They will review your assessment shortly.");
    }

    public Task<bool> IsPatientAssignedAsync(int doctorId, int patientId, CancellationToken ct = default) =>
        _db.DoctorPatients.AnyAsync(dp => dp.DoctorUserId == doctorId && dp.PatientUserId == patientId, ct);

    public async Task<DoctorSessionReview?> GetReviewForSessionAsync(int sessionId, CancellationToken ct = default) =>
        await _db.DoctorSessionReviews.AsNoTracking()
            .Include(r => r.Doctor)
            .Include(r => r.TestDecisions).ThenInclude(d => d.MedicalTest)
            .FirstOrDefaultAsync(r => r.SessionId == sessionId, ct);

    public async Task<DoctorPatient?> GetPatientAssignmentAsync(int patientId, CancellationToken ct = default)
    {
        var doctor = await GetDefaultDoctorAsync(ct);
        if (doctor == null) return null;

        return await _db.DoctorPatients.AsNoTracking()
            .Include(dp => dp.Doctor)
            .Include(dp => dp.LastConsultSession)!.ThenInclude(s => s!.SeverityResult)
            .FirstOrDefaultAsync(dp => dp.DoctorUserId == doctor.Id && dp.PatientUserId == patientId, ct);
    }

    public async Task<bool> HasPendingReviewAsync(int doctorId, int patientId, CancellationToken ct = default)
    {
        var assignment = await _db.DoctorPatients.AsNoTracking()
            .FirstOrDefaultAsync(dp => dp.DoctorUserId == doctorId && dp.PatientUserId == patientId, ct);
        if (assignment?.LastConsultSessionId == null) return false;
        return !await _db.DoctorSessionReviews.AnyAsync(r => r.SessionId == assignment.LastConsultSessionId, ct);
    }

    public async Task<(bool Success, string Message)> SaveReviewAsync(
        int doctorId,
        int patientId,
        int sessionId,
        string clinicalNotes,
        string healthAdvice,
        IReadOnlyList<DoctorTestDecisionInput> decisions,
        CancellationToken ct = default)
    {
        if (!await IsPatientAssignedAsync(doctorId, patientId, ct))
            return (false, "You are not assigned to this patient.");

        var session = await _db.UserSessions
            .Include(s => s.SeverityResult)!.ThenInclude(sr => sr!.RecommendedTests)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == patientId && s.IsSubmitted, ct);

        if (session?.SeverityResult == null)
            return (false, "No completed assessment found for this session.");

        if (string.IsNullOrWhiteSpace(clinicalNotes))
            return (false, "Clinical notes are required.");
        if (string.IsNullOrWhiteSpace(healthAdvice))
            return (false, "Health advice is required.");

        var approved = decisions.Where(d => d.Decision is DoctorTestDecisionType.Confirmed or DoctorTestDecisionType.Added).ToList();
        if (approved.Count == 0)
            return (false, "Please confirm at least one test or add a new test for the patient.");

        var existing = await _db.DoctorSessionReviews
            .Include(r => r.TestDecisions)
            .FirstOrDefaultAsync(r => r.SessionId == sessionId, ct);

        if (existing != null)
        {
            _db.DoctorTestDecisions.RemoveRange(existing.TestDecisions);
            existing.ClinicalNotes = clinicalNotes.Trim();
            existing.HealthAdvice = healthAdvice.Trim();
            existing.ReviewedAt = DateTime.UtcNow;
            existing.DoctorUserId = doctorId;
            await AddDecisionsAsync(existing, decisions, session.SeverityResult.RecommendedTests, ct);
        }
        else
        {
            var review = new DoctorSessionReview
            {
                SessionId = sessionId,
                DoctorUserId = doctorId,
                ClinicalNotes = clinicalNotes.Trim(),
                HealthAdvice = healthAdvice.Trim(),
                ReviewedAt = DateTime.UtcNow
            };
            _db.DoctorSessionReviews.Add(review);
            await _db.SaveChangesAsync(ct);
            await AddDecisionsAsync(review, decisions, session.SeverityResult.RecommendedTests, ct);
        }

        await _db.SaveChangesAsync(ct);
        return (true, "Review saved successfully. The patient can now see your approved plan.");
    }

    private async Task AddDecisionsAsync(
        DoctorSessionReview review,
        IReadOnlyList<DoctorTestDecisionInput> decisions,
        ICollection<RecommendedTest> aiTests,
        CancellationToken ct)
    {
        foreach (var d in decisions)
        {
            var medicalTestId = d.MedicalTestId;
            if (d.RecommendedTestId.HasValue)
            {
                var ai = aiTests.FirstOrDefault(t => t.Id == d.RecommendedTestId.Value);
                if (ai != null) medicalTestId = ai.MedicalTestId;
            }

            if (medicalTestId <= 0) continue;

            review.TestDecisions.Add(new DoctorTestDecision
            {
                DoctorSessionReviewId = review.Id,
                MedicalTestId = medicalTestId,
                RecommendedTestId = d.RecommendedTestId,
                Decision = d.Decision,
                Comment = string.IsNullOrWhiteSpace(d.Comment) ? null : d.Comment.Trim()
            });
        }

        await Task.CompletedTask;
    }
}

public class DoctorTestDecisionInput
{
    public int? RecommendedTestId { get; set; }
    public int MedicalTestId { get; set; }
    public DoctorTestDecisionType Decision { get; set; }
    public string? Comment { get; set; }
}
