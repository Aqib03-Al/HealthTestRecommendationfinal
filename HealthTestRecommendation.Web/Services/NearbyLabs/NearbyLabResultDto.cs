namespace HealthTestRecommendation.Web.Services.NearbyLabs;

public class NearbyLabResultDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double DistanceKm { get; set; }
    /// <summary>geoapify or overpass</summary>
    public string Source { get; set; } = "";
}
