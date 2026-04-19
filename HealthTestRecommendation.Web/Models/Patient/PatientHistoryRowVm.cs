namespace HealthTestRecommendation.Web.Models.Patient;

public class PatientHistoryRowVm
{
    public int SessionId { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public string Severity { get; set; } = "";
    public int RecommendationCount { get; set; }
}
