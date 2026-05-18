namespace HealthTestRecommendation.Web.Models.Labs;

/// <summary>Preset map centers for classroom demos (no GPS).</summary>
public class DemoCityOption
{
    public string Name { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}
