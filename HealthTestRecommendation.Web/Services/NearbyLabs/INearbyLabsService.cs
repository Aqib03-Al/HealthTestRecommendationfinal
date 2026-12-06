namespace HealthTestRecommendation.Web.Services.NearbyLabs;

public interface INearbyLabsService
{
    Task<NearbyLabsQueryResult> GetNearbyAsync(double latitude, double longitude, int radiusMeters, CancellationToken cancellationToken = default);
}
