using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;

namespace RealEstate.Api.Services;

public record TrafficCondition(TrafficCongestionLevel Level, double DelayRatio);

// DetourRatio/DistanceMeters/DurationSeconds/StraightLineMeters are all kept raw and unjudged —
// see ViabilityAnalysisService's own comment on RouteConnectivity for why (a short straight-line
// distance alone already produces a high ratio on a normal city-block turnaround, so no fixed
// threshold is applied here yet).
public record RouteConnectivity(string? RoadName, int DistanceMeters, int DurationSeconds, int StraightLineMeters, double DetourRatio);

public interface IGoogleTrafficService
{
    // Live congestion snapshot for the stretch of road between the two given points — meant to
    // be called with a nearby major road's own endpoints (NearbyRoad.Geometry), not an arbitrary
    // pair, so the measured segment is actually the road fronting the lot. Throws on failure
    // (same pattern as IRoadNetworkService/IDenueService) so the caller can log/attribute it
    // separately from "no data available."
    Task<TrafficCondition> GetTrafficConditionAsync(double originLat, double originLng, double destLat, double destLng, CancellationToken cancellationToken = default);

    // Real drivable distance from the point to EACH of the given candidate roads (not just the
    // nearest one by straight-line distance) — a river/closed street can make the geometrically
    // nearest road a worse real exit than one slightly further away in a different direction, so
    // this calls Routes API once per candidate and keeps whichever comes back with the lowest
    // DistanceMeters. Returns null when every candidate fails or none are given — never throws,
    // unlike GetTrafficConditionAsync, because this is meant to be called once per listing
    // (not per giro) and a partial candidate failure shouldn't take down the rest.
    Task<RouteConnectivity?> GetBestRouteConnectivityAsync(double lat, double lng, IReadOnlyList<NearbyRoadDto> candidates, CancellationToken cancellationToken = default);
}

public class GoogleTrafficService : IGoogleTrafficService
{
    private const string Url = "https://routes.googleapis.com/directions/v2:computeRoutes";

    // Traffic conditions shift through the day, but this is a lead-magnet snapshot, not a live
    // dashboard — a short TTL keeps repeated loads of the same listing from re-billing the
    // (paid, per-request) Routes API on every click, same reasoning as OverpassRoadNetworkService's
    // cache, just a much shorter window given how quickly traffic actually changes. Backed by
    // IPersistentCacheService (not bare IMemoryCache) for the same reason as every other billed-API
    // cache in this codebase — see PersistentCacheService's own comment — even though this cache's
    // short TTL already bounds how much a restart/deploy can cost here, unlike Places' own 24h (now
    // 30-day) window.
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);
    private const int CoordinatePrecision = 3;

    private readonly HttpClient _http;
    private readonly GoogleMapsOptions _options;
    private readonly IPersistentCacheService _cache;
    private readonly ILogger<GoogleTrafficService> _logger;

    public GoogleTrafficService(HttpClient http, IOptions<GoogleMapsOptions> options, IPersistentCacheService cache, ILogger<GoogleTrafficService> logger)
    {
        _http = http;
        _options = options.Value;
        _cache = cache;
        _logger = logger;
    }

    public Task<TrafficCondition> GetTrafficConditionAsync(double originLat, double originLng, double destLat, double destLng, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"google-traffic:{Round(originLat)}:{Round(originLng)}:{Round(destLat)}:{Round(destLng)}";
        return _cache.GetOrCreateAsync(cacheKey, CacheDuration, () => FetchAsync(originLat, originLng, destLat, destLng, cancellationToken), cancellationToken);
    }

    // Unlike GetTrafficConditionAsync's 15-minute cache (traffic shifts through the day), the
    // physical road network a static distance/duration is measured over doesn't change day to
    // day — same reasoning as OverpassRoadNetworkService's own cache, just a much longer window
    // since this is a paid call instead of a free one.
    private static readonly TimeSpan ConnectivityCacheDuration = TimeSpan.FromDays(30);

    public async Task<RouteConnectivity?> GetBestRouteConnectivityAsync(double lat, double lng, IReadOnlyList<NearbyRoadDto> candidates, CancellationToken cancellationToken = default)
    {
        RouteConnectivity? best = null;
        foreach (var candidate in candidates)
        {
            RouteConnectivity result;
            try
            {
                var cacheKey = $"google-route-distance:{Round(lat)}:{Round(lng)}:{Round(candidate.Lat)}:{Round(candidate.Lng)}";
                result = await _cache.GetOrCreateAsync(cacheKey, ConnectivityCacheDuration,
                    () => FetchDistanceAsync(lat, lng, candidate, cancellationToken), cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Google route-distance lookup failed at {Lat},{Lng} -> {DestLat},{DestLng}", lat, lng, candidate.Lat, candidate.Lng);
                continue;
            }

            if (best is null || result.DistanceMeters < best.DistanceMeters)
            {
                best = result;
            }
        }

        return best;
    }

    private async Task<RouteConnectivity> FetchDistanceAsync(double originLat, double originLng, NearbyRoadDto destination, CancellationToken cancellationToken)
    {
        var body = new
        {
            origin = new { location = new { latLng = new { latitude = originLat, longitude = originLng } } },
            destination = new { location = new { latLng = new { latitude = destination.Lat, longitude = destination.Lng } } },
            travelMode = "DRIVE"
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Goog-Api-Key", _options.RoutesApiKey);
        // No traffic/polyline fields requested (unlike GetTrafficConditionAsync's own call) —
        // this only needs the physical distance/duration, and staying to this minimal field mask
        // keeps the call on the Routes API's cheaper "Essentials" tier instead of "Pro".
        request.Headers.Add("X-Goog-FieldMask", "routes.distanceMeters,routes.duration");

        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("routes", out var routes) || routes.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("Google Routes API returned no routes.");
        }
        var route = routes[0];
        if (!route.TryGetProperty("distanceMeters", out var distanceEl) || !route.TryGetProperty("duration", out var durationEl))
        {
            throw new InvalidOperationException("Google Routes API response is missing distanceMeters/duration.");
        }

        var distanceMeters = distanceEl.GetInt32();
        var durationSeconds = ParseSeconds(durationEl.GetString());
        // Recomputed from the actual origin passed to this call, NOT destination.DistanceMeters
        // (that figure was measured from the listing's main point when nearbyRoads was fetched —
        // GetBestRouteConnectivityAsync's origin can instead be a captured AccessPoint, which
        // sits at a different spot, so reusing it here would compare a route distance from one
        // point against a straight-line distance from another).
        var straightLineMeters = (int)Math.Round(GeoFactory.DistanceMeters(originLat, originLng, destination.Lat, destination.Lng));
        var ratio = straightLineMeters > 0 ? (double)distanceMeters / straightLineMeters : 1.0;

        return new RouteConnectivity(destination.Name ?? destination.Classification, distanceMeters, durationSeconds, straightLineMeters, ratio);
    }

    private async Task<TrafficCondition> FetchAsync(double originLat, double originLng, double destLat, double destLng, CancellationToken cancellationToken)
    {
        var body = new
        {
            origin = new { location = new { latLng = new { latitude = originLat, longitude = originLng } } },
            destination = new { location = new { latLng = new { latitude = destLat, longitude = destLng } } },
            travelMode = "DRIVE",
            routingPreference = "TRAFFIC_AWARE"
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Goog-Api-Key", _options.RoutesApiKey);
        // Field mask is required by the Routes API (no default field set) — staticDuration is
        // the free-flow baseline (no traffic), duration is the current traffic-aware estimate;
        // comparing the two is the whole signal this service exists to produce.
        request.Headers.Add("X-Goog-FieldMask", "routes.duration,routes.staticDuration");

        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        // GetProperty/array-indexer throw KeyNotFoundException/ArgumentOutOfRangeException on a
        // shape the caller doesn't catch (it only expects HttpRequestException/TaskCanceledException/
        // JsonException/InvalidOperationException, same as every other best-effort lookup in
        // ViabilityAnalysisService) — an empty "routes" array (Google found no drivable route
        // between the two points) or a missing duration field would otherwise crash the whole
        // viability analysis with an unhandled exception instead of degrading gracefully.
        if (!document.RootElement.TryGetProperty("routes", out var routes) || routes.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("Google Routes API returned no routes.");
        }
        var route = routes[0];
        if (!route.TryGetProperty("duration", out var durationEl) || !route.TryGetProperty("staticDuration", out var staticDurationEl))
        {
            throw new InvalidOperationException("Google Routes API response is missing duration/staticDuration.");
        }
        var duration = ParseSeconds(durationEl.GetString());
        var staticDuration = ParseSeconds(staticDurationEl.GetString());

        var ratio = staticDuration > 0 ? (double)duration / staticDuration : 1.0;
        var level = ratio switch
        {
            < 1.15 => TrafficCongestionLevel.Low,
            < 1.4 => TrafficCongestionLevel.Moderate,
            _ => TrafficCongestionLevel.High
        };

        return new TrafficCondition(level, ratio);
    }

    // Routes API durations come back as a protobuf Duration string like "123s", not a number.
    private static int ParseSeconds(string? raw) =>
        raw is not null && raw.EndsWith('s') && int.TryParse(raw[..^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            ? seconds
            : 0;

    private static double Round(double value) => Math.Round(value, CoordinatePrecision);
}
