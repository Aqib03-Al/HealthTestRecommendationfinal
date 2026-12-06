using HealthTestRecommendation.Core.Entities;

namespace HealthTestRecommendation.Web.Models.Admin;

public class MedicalTestsIndexViewModel
{
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public List<MedicalTest> Tests { get; set; } = new();
}
