using HealthTestRecommendation.Web.Filters;
using HealthTestRecommendation.Web.Models.Labs;
using HealthTestRecommendation.Web.Services.NearbyLabs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace HealthTestRecommendation.Web.Controllers;

[RequireLogin]
public class LabsController : Controller
{
    private readonly INearbyLabsService _nearbyLabs;
    private readonly IOptions<NearbyLabsOptions> _options;

    public LabsController(INearbyLabsService nearbyLabs, IOptions<NearbyLabsOptions> options)
    {
        _nearbyLabs = nearbyLabs;
        _options = options;
    }

    public IActionResult Index()
    {
        ViewData["PatientNav"] = "labs";
        ViewData["Title"] = "Nearby labs";
        var o = _options.Value;
        var demos = o.DemoCities is { Count: > 0 }
            ? (IReadOnlyList<DemoCityOption>)o.DemoCities
            : NearbyLabsOptions.FallbackDemoCities;
        return View(new NearbyLabsPageViewModel
        {
            DefaultLatitude = o.DefaultLatitude,
            DefaultLongitude = o.DefaultLongitude,
            RadiusMeters = o.RadiusMeters,
            DemoCities = demos
        });
    }

    [HttpGet]
    public async Task<IActionResult> Nearby(double lat, double lng, int? radiusMeters, CancellationToken ct)
    {
        if (double.IsNaN(lat) || double.IsInfinity(lat) || lat < -90 || lat > 90)
            return BadRequest(new { status = "error", error = "Invalid latitude." });
        if (double.IsNaN(lng) || double.IsInfinity(lng) || lng < -180 || lng > 180)
            return BadRequest(new { status = "error", error = "Invalid longitude." });

        (lat, lng) = NormalizeLikelyPakistanLatLng(lat, lng);

        var radius = radiusMeters ?? _options.Value.RadiusMeters;
        var result = await _nearbyLabs.GetNearbyAsync(lat, lng, radius, ct);

        return Json(new
        {
            status = result.Status,
            ok = result.Status is "ok" or "empty",
            labs = result.Labs,
            searchLat = lat,
            searchLng = lng,
            provider = result.Provider,
            attribution = result.Attribution,
            message = result.Message
        });
    }

    private static (double lat, double lng) NormalizeLikelyPakistanLatLng(double lat, double lng)
    {
        var latLooksLikePkLongitude = lat is >= 60 and <= 79;
        var lngLooksLikePkLatitude = lng is >= 22 and <= 38;
        if (latLooksLikePkLongitude && lngLooksLikePkLatitude)
            return (lng, lat);
        return (lat, lng);
    }
}
