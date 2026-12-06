using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Models.Doctor;

public class DoctorDashboardViewModel
{
    public IReadOnlyList<DoctorPatientRowVm> Patients { get; set; } = Array.Empty<DoctorPatientRowVm>();
}

public class DoctorPatientRowVm
{
    public int PatientId { get; set; }
    public string PatientName { get; set; } = "";
    public DateTime? LastRecommendationAtUtc { get; set; }
    public string LastRecommendationDisplay { get; set; } = "—";
    public string? LatestSeverity { get; set; }
    public bool IsPendingReview { get; set; }
    public int? LastConsultSessionId { get; set; }
}

public class DoctorReviewViewModel
{
    public int PatientId { get; set; }
    public string PatientName { get; set; } = "";
    public int? PatientAge { get; set; }
    public string? PatientGender { get; set; }
    public int SessionId { get; set; }
    public UserSession Session { get; set; } = null!;
    public string RecommendationEngine { get; set; } = "ML model";
    public string? SeverityAdviceText { get; set; }
    public IReadOnlyList<string> RedFlagMessages { get; set; } = Array.Empty<string>();
    public IReadOnlyList<MedicalTest> AvailableTests { get; set; } = Array.Empty<MedicalTest>();
    public DoctorSessionReview? ExistingReview { get; set; }
    public bool IsEditMode { get; set; }
}

public class DoctorSaveReviewModel
{
    public int PatientId { get; set; }
    public int SessionId { get; set; }
    public string ClinicalNotes { get; set; } = "";
    public string HealthAdvice { get; set; } = "";
    public List<DoctorSaveReviewTestRow> Tests { get; set; } = new();
    public List<DoctorSaveReviewAddedTest> AddedTests { get; set; } = new();
}

public class DoctorSaveReviewTestRow
{
    public int RecommendedTestId { get; set; }
    public int MedicalTestId { get; set; }
    public string Decision { get; set; } = "Confirmed";
    public string? Comment { get; set; }
}

public class DoctorSaveReviewAddedTest
{
    public int MedicalTestId { get; set; }
    public string? Comment { get; set; }
}

public class DoctorHistoryViewModel
{
    public int PatientId { get; set; }
    public string PatientName { get; set; } = "";
    public IReadOnlyList<DoctorHistoryRowVm> Sessions { get; set; } = Array.Empty<DoctorHistoryRowVm>();
}

public class DoctorHistoryRowVm
{
    public int SessionId { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public string Severity { get; set; } = "—";
    public int RecommendationCount { get; set; }
    public bool HasDoctorReview { get; set; }
}
