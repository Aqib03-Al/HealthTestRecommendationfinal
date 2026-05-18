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
        var demos = o.DemoCities is { Count: > 0 } ? (IReadOnlyList<DemoCityOption>)o.DemoCities : NearbyLabsOptions.FallbackDemoCities;
        return View(new NearbyLabsPageViewModel
        {
            DefaultLatitude = o.DefaultLatitude,
            DefaultLongitude = o.DefaultLongitude,
            RadiusMeters = o.RadiusMeters,
            GeoapifyConfigured = !string.IsNullOrWhiteSpace(o.GeoapifyApiKey),
            DemoCities = demos
        });
    }

    /// <summary>JSON for map and list. Geoapify is used when configured; otherwise OpenStreetMap Overpass (free, no key).</summary>
    [HttpGet]
    public async Task<IActionResult> Nearby(double lat, double lng, int? radiusMeters, CancellationToken ct)
    {
        if (double.IsNaN(lat) || double.IsInfinity(lat) || lat < -90 || lat > 90)
            return BadRequest(new { ok = false, error = "Invalid latitude." });
        if (double.IsNaN(lng) || double.IsInfinity(lng) || lng < -180 || lng > 180)
            return BadRequest(new { ok = false, error = "Invalid longitude." });

        // Common mistake: Pakistan uses ~24–37°N and ~60–78°E. If values look swapped (e.g. 72°N, 30°E), fix.
        (lat, lng) = NormalizeLikelyPakistanLatLng(lat, lng);

        var radius = radiusMeters ?? _options.Value.RadiusMeters;
        var labs = await _nearbyLabs.GetNearbyAsync(lat, lng, radius, ct);
        return Json(new
        {
            ok = true,
            labs,
            searchLat = lat,
            searchLng = lng,
            sourceNote = string.IsNullOrWhiteSpace(_options.Value.GeoapifyApiKey)
                ? "OpenStreetMap (Overpass). Add GeoapifyApiKey in appsettings for richer listings."
                : "Geoapify Places (free tier)."
        });
    }

    /// <summary>If coordinates match the pattern of swapped lat/lon for Pakistan–region queries, swap back.</summary>
    private static (double lat, double lng) NormalizeLikelyPakistanLatLng(double lat, double lng)
    {
        // Pakistan: lat ~24–37, lon ~60–78. Swapped looks like lat in lon band and lon in lat band.
        var latLooksLikePkLongitude = lat is >= 60 and <= 79;
        var lngLooksLikePkLatitude = lng is >= 22 and <= 38;
        if (latLooksLikePkLongitude && lngLooksLikePkLatitude)
            return (lng, lat);
        return (lat, lng);
    }
}
