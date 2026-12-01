using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using RealEstate.Api.Extensions;

namespace RealEstate.Api.Services;

public interface IGooglePlacesService
{
    // Fallback competitor search for when DENUE genuinely has nothing registered for a
    // brand/giro that demonstrably exists (INEGI's census lags real openings) — see
    // ViabilityAnalysisService.ScoreBusinessAsync's own "Competencia directa" check, the only
    // caller. Returns the shared DenueEstablishment shape (Street/Colonia always null here, since
    // Places doesn't give those) so the caller never needs to know which source answered.
    Task<List<DenueEstablishment>> SearchNearbyAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default);
}

public class GooglePlacesService : IGooglePlacesService
{
    private const string Url = "https://places.googleapis.com/v1/places:searchText";

    // Same reasoning as DenueService's own 24h cache — a chain's nearby locations don't change
    // minute-to-minute, and this call is billed per request.
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);
    private const int CoordinatePrecision = 3;

    private readonly HttpClient _http;
    private readonly GoogleMapsOptions _options;
    private readonly IMemoryCache _cache;

    public GooglePlacesService(HttpClient http, IOptions<GoogleMapsOptions> options, IMemoryCache cache)
    {
        _http = http;
        _options = options.Value;
        _cache = cache;
    }

    public Task<List<DenueEstablishment>> SearchNearbyAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"places:{query.ToLowerInvariant()}:{Math.Round(lat, CoordinatePrecision)}:{Math.Round(lng, CoordinatePrecision)}:{radiusMeters}";
        return _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return await FetchAsync(query, lat, lng, radiusMeters, cancellationToken);
        })!;
    }

    private async Task<List<DenueEstablishment>> FetchAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken)
    {
        var body = new
        {
            textQuery = query,
            locationBias = new
            {
                circle = new
                {
                    center = new { latitude = lat, longitude = lng },
                    radius = (double)radiusMeters
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Goog-Api-Key", _options.PlacesApiKey);
        // Minimal field mask (Places API (New)'s cheapest "Text Search Essentials" tier) — this
        // fallback only ever needs a name and a point to plot, not ratings/hours/photos/etc.
        request.Headers.Add("X-Goog-FieldMask", "places.displayName,places.location");

        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        // A query with no matches returns a response with no "places" property at all (not an
        // empty array) — a genuine "nothing found" result, not a failure.
        if (!document.RootElement.TryGetProperty("places", out var places))
        {
            return new List<DenueEstablishment>();
        }

        var results = new List<DenueEstablishment>(places.GetArrayLength());
        foreach (var place in places.EnumerateArray())
        {
            if (!place.TryGetProperty("displayName", out var displayNameEl) || !displayNameEl.TryGetProperty("text", out var textEl))
                continue;
            var name = textEl.GetString();
            if (string.IsNullOrWhiteSpace(name)) continue;

            if (!place.TryGetProperty("location", out var locationEl)
                || !locationEl.TryGetProperty("latitude", out var latEl)
                || !locationEl.TryGetProperty("longitude", out var lngEl))
                continue;

            var placeLat = latEl.GetDouble();
            var placeLng = lngEl.GetDouble();
            // Text Search's locationBias is a soft ranking preference, not a hard radius filter —
            // confirmed live, 2026-12-01: it returned branches over 2 km away for a 500 m search,
            // which would have wrongly zeroed a business's score over "competition" nowhere near
            // it. Same "prefilter, then cut by exact distance" discipline as every other radius
            // search in this codebase (see GeoFactory.ApproxDegreeDelta's own comment).
            if (GeoFactory.DistanceMeters(lat, lng, placeLat, placeLng) > radiusMeters) continue;

            results.Add(new DenueEstablishment(name, null, null, placeLat, placeLng));
        }
        return results;
    }
}
