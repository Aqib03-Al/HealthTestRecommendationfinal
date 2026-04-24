namespace HealthTestRecommendation.Web.Models.Admin;

public class UserLogsViewModel
{
    public string? Search { get; set; }
    public string? LogType { get; set; }
    public List<UserLogRowViewModel> Rows { get; set; } = new();
}

public class UserLogRowViewModel
{
    public string Type { get; set; } = "";
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Module { get; set; } = "";
    public string? Details { get; set; }
    public string Timestamp { get; set; } = "";
    public DateTime OccurredAtUtc { get; set; }
}
