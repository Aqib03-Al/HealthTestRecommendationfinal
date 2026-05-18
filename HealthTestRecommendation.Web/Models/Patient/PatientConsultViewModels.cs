using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Models.Patient;

public enum PatientConsultStatusKind
{
    NoAssessment = 0,
    ReadyToConsult = 1,
    PendingReview = 2,
    Reviewed = 3
}

public class PatientConsultPageViewModel
{
    public PatientConsultStatusKind Status { get; set; }
    public string StatusLabel { get; set; } = "";
    public string StatusBadgeClass { get; set; } = "pp-consult-badge-neutral";

    public string? DoctorName { get; set; }
    public DateTime? AssignedAtUtc { get; set; }
    public string AssignedAtDisplay { get; set; } = "—";

    public int? ActiveSessionId { get; set; }
    public string? ActiveSessionDateDisplay { get; set; }
    public string? ActiveSessionSeverity { get; set; }

    public DoctorSessionReview? DoctorReview { get; set; }
    public IReadOnlyList<DoctorTestDecision> ApprovedTests { get; set; } = Array.Empty<DoctorTestDecision>();

    public IReadOnlyList<PatientConsultSessionOptionVm> SubmittedSessions { get; set; } = Array.Empty<PatientConsultSessionOptionVm>();
    public bool HasSubmittedSessions { get; set; }
}

public class PatientConsultSessionOptionVm
{
    public int SessionId { get; set; }
    public string Label { get; set; } = "";
    public string Severity { get; set; } = "—";
    public bool IsCurrentConsult { get; set; }
    public bool HasDoctorReview { get; set; }
}
