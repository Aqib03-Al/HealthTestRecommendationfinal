namespace HealthTestRecommendation.Web.Models.Admin;

public class SystemSettingsViewModel
{
    public bool MlOnline { get; set; }
    public bool DatabaseConnected { get; set; }
    public string ModelLabel { get; set; } = "Random Forest (severity and tests)";
    public string? ModelVersion { get; set; }
    public DateTime CheckedAtLocal { get; set; }
}
