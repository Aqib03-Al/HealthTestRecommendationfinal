using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace HealthTestRecommendation.Web.Services.NearbyLabs;

public class NearbyLabsService : INearbyLabsService
{
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(60);
    private const int ExpandedRadiusMeters = 15_000;
    private const int GeoLimit = 30;

    private static readonly string[] OverpassEndpoints =
    [
        "https://overpass-api.de/api/interpreter",
        "https://overpass.private.coffee/api/interpreter"
    ];

    private readonly IHttpClientFactory _httpFactory;
    private readonly IOptions<NearbyLabsOptions> _options;
    private readonly IMemoryCache _cache;
    private readonly ILogger<NearbyLabsService> _logger;

    public NearbyLabsService(
        IHttpClientFactory httpFactory,
        IOptions<NearbyLabsOptions> options,
        IMemoryCache cache,
        ILogger<NearbyLabsService> logger)
    {
        _httpFactory = httpFactory;
        _options = options;
        _cache = cache;
        _logger = logger;
    }

    public async Task<NearbyLabsQueryResult> GetNearbyAsync(
        double latitude,
        double longitude,
        int radiusMeters,
        CancellationToken cancellationToken = default)
    {
        var opt = _options.Value;
        var radius = Math.Clamp(radiusMeters, 500, 50_000);
        var max = Math.Clamp(opt.MaxResults, 1, 40);
        var cacheKey =
            $"nearby-labs:{latitude.ToString("F3", CultureInfo.InvariantCulture)}:" +
            $"{longitude.ToString("F3", CultureInfo.InvariantCulture)}:{radius}";

        if (_cache.TryGetValue(cacheKey, out NearbyLabsQueryResult? cached) && cached != null)
            return cached;

        var apiKey = ExtractApiKey(opt.GeoapifyApiKey);
        Exception? lastError = null;
        var anyProviderReached = false;

        if (!string.IsNullOrEmpty(apiKey))
        {
            try
            {
                var geo = await FetchGeoapifyWithRadiusRetryAsync(latitude, longitude, radius, apiKey, cancellationToken)
                    .ConfigureAwait(false);
                anyProviderReached = true;
                var finalized = FinalizeList(geo, latitude, longitude, max, Math.Max(radius, ExpandedRadiusMeters));
                var result = finalized.Count > 0
                    ? NearbyLabsQueryResult.Ok(finalized, "geoapify")
                    : NearbyLabsQueryResult.Empty("geoapify");
                // Empty from Geoapify: still try Overpass for denser OSM coverage.
                if (result.Status == "ok")
                {
                    _cache.Set(cacheKey, result, CacheDuration);
                    return result;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (IsProviderFailure(ex))
            {
                lastError = ex;
                _logger.LogWarning(ex, "Geoapify nearby labs failed; trying Overpass.");
            }
        }

        foreach (var endpoint in OverpassEndpoints)
        {
            try
            {
                var over = await FetchOverpassAsync(latitude, longitude, radius, max, endpoint, cancellationToken)
                    .ConfigureAwait(false);
                anyProviderReached = true;
                var finalized = FinalizeList(over, latitude, longitude, max, radius);
                var result = finalized.Count > 0
                    ? NearbyLabsQueryResult.Ok(finalized, "overpass")
                    : NearbyLabsQueryResult.Empty("overpass");
                _cache.Set(cacheKey, result, CacheDuration);
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (IsProviderFailure(ex))
            {
                lastError = ex;
                _logger.LogWarning(ex, "Overpass endpoint {Endpoint} failed; trying next provider.", endpoint);
            }
        }

        if (!anyProviderReached)
        {
            _logger.LogError(lastError, "All nearby-labs providers failed.");
            return NearbyLabsQueryResult.Error();
        }

        // Providers responded but nothing found.
        var empty = NearbyLabsQueryResult.Empty(string.IsNullOrEmpty(apiKey) ? "overpass" : "geoapify");
        _cache.Set(cacheKey, empty, CacheDuration);
        return empty;
    }

    private async Task<List<NearbyLabResultDto>> FetchGeoapifyWithRadiusRetryAsync(
        double lat, double lng, int radiusMeters, string apiKey, CancellationToken ct)
    {
        var first = await FetchGeoapifyAsync(lat, lng, radiusMeters, GeoLimit, apiKey, ct).ConfigureAwait(false);
        if (first.Count > 0)
            return first;

        if (radiusMeters < ExpandedRadiusMeters)
        {
            _logger.LogInformation(
                "Geoapify returned 0 at {Radius}m; retrying at {Expanded}m.",
                radiusMeters, ExpandedRadiusMeters);
            return await FetchGeoapifyAsync(lat, lng, ExpandedRadiusMeters, GeoLimit, apiKey, ct).ConfigureAwait(false);
        }

        return first;
    }

    private static IReadOnlyList<NearbyLabResultDto> FinalizeList(
        List<NearbyLabResultDto> raw, double originLat, double originLng, int max, int radiusMeters)
    {
        var radiusKm = radiusMeters / 1000.0;
        var maxAllowKm = Math.Max(radiusKm * 1.25, radiusKm + 3);

        foreach (var r in raw)
            r.DistanceKm = Math.Round(HaversineKm(originLat, originLng, r.Latitude, r.Longitude), 2);

        raw = raw.Where(r => r.DistanceKm <= maxAllowKm).ToList();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<NearbyLabResultDto>();
        foreach (var r in raw.OrderBy(x => x.DistanceKm))
        {
            var key = r.Latitude.ToString("F4", CultureInfo.InvariantCulture) + "|" +
                      r.Longitude.ToString("F4", CultureInfo.InvariantCulture) + "|" +
                      r.Name.Trim().ToLowerInvariant();
            if (!seen.Add(key)) continue;
            list.Add(r);
            if (list.Count >= max) break;
        }

        return list;
    }

    private async Task<List<NearbyLabResultDto>> FetchGeoapifyAsync(
        double lat, double lng, int radiusMeters, int limit, string apiKey, CancellationToken ct)
    {
        var client = _httpFactory.CreateClient("geoapify");
        var la = lat.ToString(CultureInfo.InvariantCulture);
        var lo = lng.ToString(CultureInfo.InvariantCulture);

        // Prefer hospital + clinic + laboratory; fall back if a category is rejected by the API.
        string[] categorySets =
        [
            "healthcare.hospital,healthcare.clinic_or_praxis,healthcare.laboratory_testing",
            "healthcare.hospital,healthcare.clinic_or_praxis",
            "healthcare"
        ];

        HttpResponseMessage? response = null;
        foreach (var categories in categorySets)
        {
            response?.Dispose();
            var url =
                "https://api.geoapify.com/v2/places?categories=" + Uri.EscapeDataString(categories) +
                "&filter=circle:" + lo + "," + la + "," + radiusMeters.ToString(CultureInfo.InvariantCulture) +
                "&bias=proximity:" + lo + "," + la +
                "&limit=" + limit.ToString(CultureInfo.InvariantCulture) +
                "&apiKey=" + Uri.EscapeDataString(apiKey);

            response = await SendWithTimeoutAsync(client, new HttpRequestMessage(HttpMethod.Get, url), ct)
                .ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                break;
            if ((int)response.StatusCode is 429 or >= 500)
            {
                EnsureProviderSuccess(response);
                break;
            }
        }

        using (response)
        {
            EnsureProviderSuccess(response!);


            await using var stream = await response!.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);

            var list = new List<NearbyLabResultDto>();
            if (!doc.RootElement.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
                return list;

            var i = 0;
            foreach (var feature in features.EnumerateArray())
            {
                if (!feature.TryGetProperty("geometry", out var geom) || geom.ValueKind != JsonValueKind.Object) continue;
                if (!geom.TryGetProperty("coordinates", out var coords) || coords.ValueKind != JsonValueKind.Array) continue;
                double flat = 0, flon = 0;
                var coordIdx = 0;
                foreach (var c in coords.EnumerateArray())
                {
                    if (coordIdx == 0) flon = c.GetDouble();
                    else if (coordIdx == 1) flat = c.GetDouble();
                    coordIdx++;
                }

                if (coordIdx < 2) continue;
                if (!feature.TryGetProperty("properties", out var props) || props.ValueKind != JsonValueKind.Object) continue;

                var name = TryGetString(props, "name");
                if (string.IsNullOrWhiteSpace(name))
                    name = TryGetString(props, "formatted") ?? "Healthcare facility";

                var address = TryGetString(props, "formatted");
                var id = TryGetString(props, "place_id") ?? $"geoapify-{i++}";

                list.Add(new NearbyLabResultDto
                {
                    Id = id,
                    Name = name.Trim(),
                    Address = address,
                    Latitude = flat,
                    Longitude = flon,
                    DistanceKm = 0,
                    Source = "geoapify"
                });
            }

            return list;
        }
    }

    private async Task<List<NearbyLabResultDto>> FetchOverpassAsync(
        double lat, double lng, int radiusMeters, int max, string endpoint, CancellationToken ct)
    {
        var client = _httpFactory.CreateClient("overpass");
        var r = radiusMeters.ToString(CultureInfo.InvariantCulture);
        var la = lat.ToString(CultureInfo.InvariantCulture);
        var lo = lng.ToString(CultureInfo.InvariantCulture);
        var cap = Math.Max(1, Math.Min(max, 40));
        var query = new StringBuilder()
            .AppendLine("[out:json][timeout:8];")
            .AppendLine("(")
            .AppendLine($"  node[\"healthcare\"=\"laboratory\"](around:{r},{la},{lo});")
            .AppendLine($"  node[\"healthcare\"=\"clinic\"](around:{r},{la},{lo});")
            .AppendLine($"  node[\"amenity\"=\"hospital\"](around:{r},{la},{lo});")
            .AppendLine($"  node[\"amenity\"=\"clinic\"](around:{r},{la},{lo});")
            .AppendLine($"  node[\"amenity\"=\"doctors\"](around:{r},{la},{lo});")
            .AppendLine($"  way[\"amenity\"=\"hospital\"](around:{r},{la},{lo});")
            .AppendLine($"  way[\"healthcare\"=\"laboratory\"](around:{r},{la},{lo});")
            .AppendLine($"  way[\"healthcare\"=\"clinic\"](around:{r},{la},{lo});")
            .AppendLine($"  way[\"amenity\"=\"clinic\"](around:{r},{la},{lo});")
            .AppendLine(");")
            .AppendLine($"out center {cap};")
            .ToString();

        using var content = new StringContent(
            $"data={Uri.EscapeDataString(query)}", Encoding.UTF8, "application/x-www-form-urlencoded");
        content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded") { CharSet = "utf-8" };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = content };
        using var response = await SendWithTimeoutAsync(client, request, ct).ConfigureAwait(false);
        EnsureProviderSuccess(response);

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);

        var list = new List<NearbyLabResultDto>();
        if (!doc.RootElement.TryGetProperty("elements", out var elements) || elements.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var el in elements.EnumerateArray())
        {
            if (!el.TryGetProperty("type", out var typeEl) || typeEl.ValueKind != JsonValueKind.String) continue;
            var type = typeEl.GetString();
            double? flat = null, flon = null;

            if (type == "node")
            {
                if (el.TryGetProperty("lat", out var latEl) && el.TryGetProperty("lon", out var lonEl))
                {
                    flat = latEl.GetDouble();
                    flon = lonEl.GetDouble();
                }
            }
            else if (type == "way")
            {
                if (el.TryGetProperty("center", out var c) && c.ValueKind == JsonValueKind.Object
                    && c.TryGetProperty("lat", out var clat) && c.TryGetProperty("lon", out var clon))
                {
                    flat = clat.GetDouble();
                    flon = clon.GetDouble();
                }
            }

            if (!flat.HasValue || !flon.HasValue) continue;

            var tags = el.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Object ? t : default;
            var name = tags.ValueKind == JsonValueKind.Object
                ? (TryGetString(tags, "name:en") ?? TryGetString(tags, "name") ?? TryGetString(tags, "operator"))
                : null;
            if (string.IsNullOrWhiteSpace(name))
                name = "Medical facility";

            var addr = tags.ValueKind == JsonValueKind.Object ? FormatOsmAddress(tags) : null;
            var id = el.TryGetProperty("id", out var idEl) && idEl.TryGetInt64(out var osmId)
                ? $"{type}-{osmId}"
                : $"osm-{Guid.NewGuid():N}";

            list.Add(new NearbyLabResultDto
            {
                Id = id,
                Name = name.Trim(),
                Address = addr,
                Latitude = flat.Value,
                Longitude = flon.Value,
                DistanceKm = 0,
                Source = "overpass"
            });
        }

        return list;
    }

    private static async Task<HttpResponseMessage> SendWithTimeoutAsync(
        HttpClient client, HttpRequestMessage request, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(ProviderTimeout);
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
            .ConfigureAwait(false);
    }

    private static void EnsureProviderSuccess(HttpResponseMessage response)
    {
        var code = (int)response.StatusCode;
        if (response.IsSuccessStatusCode)
            return;

        // Never ignore rate limits / server errors — treat as provider failure.
        if (response.StatusCode == HttpStatusCode.TooManyRequests || code >= 500)
            throw new HttpRequestException($"Provider HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");

        if (code >= 400)
            throw new HttpRequestException($"Provider HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
    }

    private static bool IsProviderFailure(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException or JsonException;

    /// <summary>
    /// Accepts a bare key or a pasted Geoapify URL that contains apiKey=.
    /// </summary>
    internal static string ExtractApiKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "";

        var value = raw.Trim();
        if (!value.Contains("apiKey=", StringComparison.OrdinalIgnoreCase))
            return value;

        try
        {
            // Full URL pasted by mistake — extract query param.
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
            {
                var query = uri.Query.TrimStart('?');
                foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = part.Split('=', 2);
                    if (kv.Length == 2 && kv[0].Equals("apiKey", StringComparison.OrdinalIgnoreCase))
                        return Uri.UnescapeDataString(kv[1]).Trim();
                }
            }
        }
        catch
        {
            // fall through
        }

        var idx = value.IndexOf("apiKey=", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            var rest = value[(idx + "apiKey=".Length)..];
            var amp = rest.IndexOf('&');
            return (amp >= 0 ? rest[..amp] : rest).Trim();
        }

        return value;
    }

    private static string? TryGetString(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var p) || p.ValueKind != JsonValueKind.String) return null;
        var s = p.GetString();
        return string.IsNullOrWhiteSpace(s) ? null : s;
    }

    private static string? FormatOsmAddress(JsonElement tags)
    {
        var street = TryGetString(tags, "addr:street");
        var city = TryGetString(tags, "addr:city");
        var parts = new[] { street, city }.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        return parts.Length == 0 ? null : string.Join(", ", parts);
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 6371;
        static double Rad(double d) => d * (Math.PI / 180);
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return r * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
