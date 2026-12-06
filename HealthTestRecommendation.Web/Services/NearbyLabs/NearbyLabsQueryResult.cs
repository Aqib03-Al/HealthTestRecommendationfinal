namespace HealthTestRecommendation.Web.Services.NearbyLabs;

public class NearbyLabsQueryResult
{
    /// <summary>ok | empty | error</summary>
    public string Status { get; set; } = "error";

    public string? Message { get; set; }

    /// <summary>geoapify | overpass</summary>
    public string? Provider { get; set; }

    public string Attribution { get; set; } = "© OpenStreetMap contributors";

    public IReadOnlyList<NearbyLabResultDto> Labs { get; set; } = Array.Empty<NearbyLabResultDto>();

    public static NearbyLabsQueryResult Ok(IReadOnlyList<NearbyLabResultDto> labs, string provider) => new()
    {
        Status = "ok",
        Provider = provider,
        Labs = labs,
        Attribution = provider == "geoapify"
            ? "Powered by Geoapify · © OpenStreetMap contributors"
            : "© OpenStreetMap contributors"
    };

    public static NearbyLabsQueryResult Empty(string provider) => new()
    {
        Status = "empty",
        Provider = provider,
        Message = "No labs or clinics found near this location.",
        Labs = Array.Empty<NearbyLabResultDto>(),
        Attribution = provider == "geoapify"
            ? "Powered by Geoapify · © OpenStreetMap contributors"
            : "© OpenStreetMap contributors"
    };

    public static NearbyLabsQueryResult Error(string? message = null) => new()
    {
        Status = "error",
        Message = message ?? "We couldn't reach the map service right now. Please try again.",
        Labs = Array.Empty<NearbyLabResultDto>(),
        Attribution = "© OpenStreetMap contributors"
    };
}
