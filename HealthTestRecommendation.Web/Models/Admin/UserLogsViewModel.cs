namespace HealthTestRecommendation.Web.Models.Admin;

public class UserLogsViewModel
{
    public string? Search { get; set; }
    public string? LogType { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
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
