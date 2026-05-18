namespace HealthTestRecommendation.Web.Services.NearbyLabs;

public interface INearbyLabsService
{
    Task<IReadOnlyList<NearbyLabResultDto>> GetNearbyAsync(double latitude, double longitude, int radiusMeters, CancellationToken cancellationToken = default);
}
