using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Models.Patient;

public class ResultsPageViewModel
{
    public UserSession Session { get; set; } = null!;
    public DoctorSessionReview? DoctorReview { get; set; }
    public bool IsAssignedToDoctor { get; set; }
    public bool HasPendingDoctorReview { get; set; }
    public string? AssignedDoctorName { get; set; }
}
