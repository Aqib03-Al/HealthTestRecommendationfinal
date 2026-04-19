using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Models.Patient;

public class PatientDashboardViewModel
{
    public string UserName { get; set; } = "";
    public string AvatarUrl { get; set; } = "";

    public bool HasLastAssessment { get; set; }
    public DateTime? LastAssessmentAtUtc { get; set; }
    public string LastAssessmentDisplay { get; set; } = "—";
    public string LastAssessmentRelative { get; set; } = "";

    public int PendingRecommendationCount { get; set; }
    public int InProgressSessionCount { get; set; }
    public int? LatestSubmittedSessionId { get; set; }

    public SeverityLevel? CurrentSeverity { get; set; }
    public int SeverityScorePercent { get; set; }
    public string SeverityLabelUpper => CurrentSeverity.HasValue
        ? CurrentSeverity.Value.ToString().ToUpperInvariant()
        : "—";

    public bool HasSeverityTrend { get; set; }
    public int? SeverityTrendDeltaPercent { get; set; }
    public bool SeverityTrendIsIncrease { get; set; }

    public IReadOnlyList<PatientRecommendationRowVm> RecentRecommendations { get; set; } = Array.Empty<PatientRecommendationRowVm>();

    public bool ShowTipsComingSoon { get; set; } = true;
    public bool ShowMapComingSoon { get; set; } = true;
    public bool ShowNotificationsComingSoon { get; set; } = true;
}

public class PatientRecommendationRowVm
{
    public int RecommendedTestId { get; set; }
    public int SessionId { get; set; }
    public string TestName { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string UrgencyLabel { get; set; } = "";
    public string UrgencyBadgeClass { get; set; } = "pp-urgency-standard";
}
