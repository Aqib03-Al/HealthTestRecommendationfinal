namespace HealthTestRecommendation.Web.Models.Labs;

public class NearbyLabsPageViewModel
{
    public double DefaultLatitude { get; set; }
    public double DefaultLongitude { get; set; }
    public int RadiusMeters { get; set; }
    public bool GeoapifyConfigured { get; set; }

    public IReadOnlyList<DemoCityOption> DemoCities { get; set; } = Array.Empty<DemoCityOption>();
}
