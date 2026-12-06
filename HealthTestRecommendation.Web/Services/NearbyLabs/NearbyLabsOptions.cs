using HealthTestRecommendation.Web.Models.Labs;

namespace HealthTestRecommendation.Web.Services.NearbyLabs;

public class NearbyLabsOptions
{
    /// <summary>Optional Geoapify API key (free tier). When set, Geoapify is tried first for richer results.</summary>
    public string GeoapifyApiKey { get; set; } = "";

    /// <summary>Initial map center / default when only one demo is needed (Vehari).</summary>
    public double DefaultLatitude { get; set; } = 30.1692;

    public double DefaultLongitude { get; set; } = 72.3187;

    public int RadiusMeters { get; set; } = 15000;

    public int MaxResults { get; set; } = 20;

    /// <summary>Preset cities for demo buttons (Multan, Vehari, etc.).</summary>
    public List<DemoCityOption> DemoCities { get; set; } =
    [
        new() { Name = "Vehari", Latitude = 30.1692, Longitude = 72.3187 },
        new() { Name = "Multan", Latitude = 30.1978, Longitude = 71.4711 },
        new() { Name = "Lahore", Latitude = 31.5204, Longitude = 74.3587 },
        new() { Name = "Islamabad", Latitude = 33.6844, Longitude = 73.0479 }
    ];

    public static readonly IReadOnlyList<DemoCityOption> FallbackDemoCities =
    [
        new() { Name = "Vehari", Latitude = 30.1692, Longitude = 72.3187 },
        new() { Name = "Multan", Latitude = 30.1978, Longitude = 71.4711 },
        new() { Name = "Lahore", Latitude = 31.5204, Longitude = 74.3587 },
        new() { Name = "Islamabad", Latitude = 33.6844, Longitude = 73.0479 }
    ];
}
