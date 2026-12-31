using System.Text;
using System.Text.Json;
using System.Linq;
using Microsoft.Extensions.Options;
using RealEstate.Api.Extensions;

namespace RealEstate.Api.Services;

// Richer shape than DenueEstablishment (adds Address/Rating) — moved server-side 2026-12-09 from a
// client-side google.maps.places.PlacesService call (ListingDetailComponent's own searchNearbySchools),
// which ran uncached, in the visitor's own browser, on every single listing-detail page view. Rating is
// Google's own place rating, same as DenueEstablishment's own callers never claim an academic-quality
// score (e.g. GreatSchools) — this app has no access to that kind of data.
public record NearbyPlace(string Name, string? Address, double? Rating, double Lat, double Lng);

// All Google's terms let us keep of a Places result: its ID (no limit) and its coordinates (30 days).
// Never its name, address or rating.
public record PlaceRef(string Id, double Lat, double Lng);

// A search Google has already answered and that is still stored; an empty list is a real "none there".
public record StoredPlaces(List<DenueEstablishment> Places, DateOnly? CheckedOn);

public interface IGooglePlacesService
{
    // Never calls Google: null when this search has no stored answer.
    Task<StoredPlaces?> StoredNearbyAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default) =>
        Task.FromResult<StoredPlaces?>(null);

    // False with the kill switch off or for an anonymous caller: an empty answer then means "not
    // asked", not "nothing there".
    bool IsEnabled => true;

    // Fallback competitor search for when DENUE genuinely has nothing registered for a
    // brand/giro that demonstrably exists (INEGI's census lags real openings) — see
    // ViabilityAnalysisService.ScoreBusinessAsync's own "Competencia directa" check, the only
    // caller. Returns the shared DenueEstablishment shape (Street/Colonia always null here, since
    // Places doesn't give those) so the caller never needs to know which source answered.
    Task<List<DenueEstablishment>> SearchNearbyAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default);

    // Separate from SearchNearbyAsync above (different field mask/cache namespace — this one asks
    // for and returns Address/Rating, which the competitor-fallback use never needs) rather than
    // widening DenueEstablishment itself, which exists specifically to interoperate with DENUE's own
    // shape and would be misleading with Rating always null for every DENUE-sourced result.
    Task<List<NearbyPlace>> SearchNearbyWithDetailsAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default);

    // For a category that Google already classifies by its own Places "type" (school, pharmacy,
    // hospital, shopping_mall, park, bank, gas_station, transit_station, convenience_store, gym) —
    // see GeomarketingController.PoiCategoryTypes/PlacesCount. Unlike SearchNearbyAsync's Text
    // Search, this returns every place of that type regardless of its name, matching what the old
    // client-side google.maps.places.PlacesService.nearbySearch({ type }) call (no keyword) used to
    // return — a Text Search on a generic word like "escuela" would miss a place named
    // "Colegio Americano" even though it's a type=school result.
    Task<List<DenueEstablishment>> SearchNearbyByTypeAsync(string placeType, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default);
}

public class GooglePlacesService : IGooglePlacesService
{
    private const string Url = "https://places.googleapis.com/v1/places:searchText";
    private const string NearbyUrl = "https://places.googleapis.com/v1/places:searchNearby";

    // Same reasoning as DenueService's own cache — a chain's nearby locations don't change
    // minute-to-minute, and this call is billed per request. Backed by IPersistentCacheService (not
    // bare IMemoryCache) specifically because this one is billed — see that service's own comment
    // for why an in-memory-only cache in front of a paid API is a real cost problem, confirmed live
    // 2026-12-09 (a sustained ~$200/day in Places API charges, well before anything today's session
    // did, traced to this exact gap: routine deploys/restarts wiping the cache clean). 30 days, not
    // 24h (bumped the same day, user's own call) — this data doesn't move on a daily cadence either.
    private static readonly TimeSpan CacheDuration = TimeSpan.FromDays(30);

    // Widened from 3 to 2 decimal degrees (~111m grid cell -> ~1.1km) 2026-12-19 so two lot
    // analyses a block apart (same colonia, same giro, same radius) share a cache entry instead of
    // each paying for its own fresh call. Safe only because the Google query itself is now
    // centered on the ROUNDED point (not the caller's exact one) with its radius padded by
    // GridPaddingMeters below, and every caller re-filters the raw result by its OWN exact
    // distance after reading from cache (see Fetch* methods) — a cached entry is never handed back
    // pre-filtered around some other caller's point. Before this, FetchAsync baked an
    // exact-distance cut into the cached value using whichever caller's coordinates happened to
    // trigger the cache miss, which would have made this widening silently wrong for every other
    // caller sharing that cell.
    private const int CoordinatePrecision = 2;

    // Must cover the worst-case distance from any point inside a CoordinatePrecision grid cell to
    // its rounded center: half of 0.01° is ~556 m in latitude and, at Mexico's latitudes (~19-25°
    // N), a bit less in longitude — ~800 m covers the diagonal with margin. Added to the radius
    // sent to Google (never to the exact post-filter below) so the search area the cache entry was
    // built from fully contains every real caller's true radius, regardless of where in the cell
    // that caller's actual point sits.
    private const int GridPaddingMeters = 800;

    private readonly HttpClient _http;
    private readonly GoogleMapsOptions _options;
    private readonly IPersistentCacheService _cache;

    private readonly IHttpContextAccessor? _httpContext;

    // Only registered users spend Places calls. No request at all means a background job.
    private bool CallerMayBuy => _httpContext?.HttpContext is not { } http || http.User.Identity?.IsAuthenticated == true;

    public GooglePlacesService(HttpClient http, IOptions<GoogleMapsOptions> options, IPersistentCacheService cache, IHttpContextAccessor? httpContext = null)
    {
        _httpContext = httpContext;
        _http = http;
        _options = options.Value;
        _cache = cache;
    }

    public bool IsEnabled => _options.PlacesApiEnabled && CallerMayBuy;

    // A result as Google answered it; only Ref() of it is ever stored.
    private sealed record FoundPlace(string Id, string Name, double Lat, double Lng);

    private static PlaceRef Ref(FoundPlace p) => new(p.Id, p.Lat, p.Lng);

    // Names are never returned from here, even on the call that paid for them: these results reach the
    // analysis, which is cached and saved in generated reports. Each one is labelled with the query.
    public async Task<List<DenueEstablishment>> SearchNearbyAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default)
    {
        var roundedLat = Math.Round(lat, CoordinatePrecision);
        var roundedLng = Math.Round(lng, CoordinatePrecision);
        var cacheKey = TextSearchKey(query, lat, lng, radiusMeters);
        // Raw candidates from the shared cache entry, centered on the rounded point with a padded
        // radius — never pre-filtered to any one caller's exact distance (see CoordinatePrecision's
        // own comment). Every caller, cache hit or miss, re-filters by its own true distance below.
        var candidates = await CachedOrFetchAsync(cacheKey, async () =>
        {
            var found = await FetchAsync(query, roundedLat, roundedLng, radiusMeters + GridPaddingMeters, cancellationToken);
            // The chain filter reads names, so it has to run before they are dropped.
            var names = found.Select(p => new DenueEstablishment(p.Name, null, null, p.Lat, p.Lng)).ToList();
            var kept = ChainNameFilter.Apply(query, names).Select(e => (e.Lat, e.Lng)).ToHashSet();
            return found.Where(p => kept.Contains((p.Lat, p.Lng))).Select(Ref).ToList();
        }, cancellationToken);
        return candidates.Where(c => GeoFactory.DistanceMeters(lat, lng, c.Lat, c.Lng) <= radiusMeters)
            .Select(c => new DenueEstablishment(query, null, null, c.Lat, c.Lng))
            .ToList();
    }

    private static string TextSearchKey(string query, double lat, double lng, int radiusMeters) =>
        $"places-ref:{query.ToLowerInvariant()}:{Math.Round(lat, CoordinatePrecision)}:{Math.Round(lng, CoordinatePrecision)}:{radiusMeters}";

    public async Task<StoredPlaces?> StoredNearbyAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default)
    {
        var cacheKey = TextSearchKey(query, lat, lng, radiusMeters);
        var stored = await _cache.TryGetAsync<List<PlaceRef>>(cacheKey, cancellationToken);
        if (stored is null) return null;

        var expiresAt = await _cache.ExpiresAtAsync(cacheKey, cancellationToken);
        // Mexico City date, like the rest of the app.
        DateOnly? checkedOn = expiresAt is { } end ? DateOnly.FromDateTime(end.Subtract(CacheDuration).AddHours(-6)) : null;
        var places = stored.Where(c => GeoFactory.DistanceMeters(lat, lng, c.Lat, c.Lng) <= radiusMeters)
            .Select(c => new DenueEstablishment(query, null, null, c.Lat, c.Lng))
            .ToList();
        return new StoredPlaces(places, checkedOn);
    }

    // Not stored at all: the name, address and rating are the whole point, and none may be kept.
    public async Task<List<NearbyPlace>> SearchNearbyWithDetailsAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled) return new List<NearbyPlace>();
        var results = await FetchWithDetailsAsync(query, lat, lng, radiusMeters, cancellationToken);
        return results.Where(c => GeoFactory.DistanceMeters(lat, lng, c.Lat, c.Lng) <= radiusMeters).ToList();
    }

    // Only used to draw a map layer, so whoever pays for the lookup sees the names; a later visitor
    // served from the stored IDs and coordinates sees the pins without them.
    public async Task<List<DenueEstablishment>> SearchNearbyByTypeAsync(string placeType, double lat, double lng, int radiusMeters, CancellationToken cancellationToken = default)
    {
        var roundedLat = Math.Round(lat, CoordinatePrecision);
        var roundedLng = Math.Round(lng, CoordinatePrecision);
        // Own namespace — a type-only lookup and a text query can legitimately
        // share the same coordinates/radius while meaning something different.
        var cacheKey = $"places-type-ref:{placeType}:{roundedLat}:{roundedLng}:{radiusMeters}";
        List<FoundPlace>? live = null;
        var candidates = await CachedOrFetchAsync(cacheKey, async () =>
        {
            live = await FetchByTypeAsync(placeType, roundedLat, roundedLng, radiusMeters + GridPaddingMeters, cancellationToken);
            return live.Select(Ref).ToList();
        }, cancellationToken);
        var shown = live?.Select(p => new DenueEstablishment(p.Name, null, null, p.Lat, p.Lng))
            ?? candidates.Select(c => new DenueEstablishment(string.Empty, null, null, c.Lat, c.Lng));
        return shown.Where(c => GeoFactory.DistanceMeters(lat, lng, c.Lat, c.Lng) <= radiusMeters).ToList();
    }

    // The kill switch stops new (billed) calls, not the use of what is already stored and still
    // fresh. With it off, a miss is an empty answer that is NOT stored, so turning it back on asks
    // Google instead of serving that emptiness for 30 days.
    private async Task<List<T>> CachedOrFetchAsync<T>(string cacheKey, Func<Task<List<T>>> fetch, CancellationToken cancellationToken) =>
        IsEnabled
            ? await _cache.GetOrCreateAsync(cacheKey, CacheDuration, fetch, cancellationToken)
            : await _cache.TryGetAsync<List<T>>(cacheKey, cancellationToken) ?? new List<T>();

    // lat/lng/radiusMeters here are already the CACHE-GRID values (rounded center, radius padded
    // by GridPaddingMeters) that SearchNearbyAsync builds — never a real caller's exact point —
    // since this result is shared via cache across every caller in that grid cell.
    private async Task<List<FoundPlace>> FetchAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken)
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
        request.Headers.Add("X-Goog-FieldMask", "places.id,places.displayName,places.location");

        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        // A query with no matches returns a response with no "places" property at all (not an
        // empty array) — a genuine "nothing found" result, not a failure.
        if (!document.RootElement.TryGetProperty("places", out var places))
        {
            return new List<FoundPlace>();
        }

        var results = new List<FoundPlace>(places.GetArrayLength());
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
            // confirmed live, 2026-12-01: it returned branches over 2 km away for a 500 m search.
            // This is only a prefilter against the (already padded) grid-cell radius above — the
            // real per-caller cut against its own true radius happens in SearchNearbyAsync,
            // after this cached list comes back.
            if (GeoFactory.DistanceMeters(lat, lng, placeLat, placeLng) > radiusMeters) continue;

            results.Add(new FoundPlace(PlaceId(place), name, placeLat, placeLng));
        }
        return DeduplicateByLocation(results, r => r.Lat, r => r.Lng, r => r.Name);
    }

    private static string PlaceId(JsonElement place) =>
        place.TryGetProperty("id", out var id) ? id.GetString() ?? string.Empty : string.Empty;

    // A Text Search for a brand/keyword (e.g. "OXXO") also matches an unrelated service hosted
    // inside that same store and named after it (an in-store Amazon/DHL/Western Union counter,
    // whose own Places listing is literally named e.g. "Amazon Counter - OXXO-Uranga PBF") — Google
    // gives that counter its own place, sitting at the exact same coordinates as the store itself.
    // Found 2026-12-15: the opportunity tool's competitor pins showed "2 OXXOs" on top of each
    // other at one real store. Rather than a brand-specific name blocklist (Amazon/DHL/Western
    // Union/...), group every result by its own (rounded) coordinates — two entries within ~1m are
    // the same physical place regardless of name — and keep only the one with the shortest name,
    // since the host business's own listing is reliably shorter than a hyphenated sub-service one
    // ("OXXO Uranga PBF" vs "Amazon Counter - OXXO-Uranga PBF"). Applied to every Text/Nearby Search
    // result this service returns, not just "oxxo" — the exact same failure mode can hit Walmart,
    // Chedraui, or any other brand query with a co-located counter service.
    private static List<T> DeduplicateByLocation<T>(List<T> results, Func<T, double> lat, Func<T, double> lng, Func<T, string> name)
    {
        return results
            .GroupBy(r => (Math.Round(lat(r), 5), Math.Round(lng(r), 5)))
            .Select(group => group.OrderBy(r => name(r).Length).First())
            .ToList();
    }

    // Same grid-cell caveat as FetchAsync above — lat/lng/radiusMeters are the rounded, padded
    // cache-grid values, not a real caller's exact point.
    private async Task<List<NearbyPlace>> FetchWithDetailsAsync(string query, double lat, double lng, int radiusMeters, CancellationToken cancellationToken)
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
        request.Headers.Add("X-Goog-FieldMask", "places.displayName,places.location,places.rating,places.formattedAddress");

        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("places", out var places))
        {
            return new List<NearbyPlace>();
        }

        var results = new List<NearbyPlace>(places.GetArrayLength());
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
            // Prefilter against the padded grid-cell radius only — SearchNearbyWithDetailsAsync
            // applies the real per-caller cut afterward, same as FetchAsync above.
            if (GeoFactory.DistanceMeters(lat, lng, placeLat, placeLng) > radiusMeters) continue;

            var address = place.TryGetProperty("formattedAddress", out var addressEl) ? addressEl.GetString() : null;
            double? rating = place.TryGetProperty("rating", out var ratingEl) && ratingEl.ValueKind == JsonValueKind.Number
                ? ratingEl.GetDouble()
                : null;

            results.Add(new NearbyPlace(name, address, rating, placeLat, placeLng));
        }
        return DeduplicateByLocation(results, r => r.Lat, r => r.Lng, r => r.Name);
    }

    // Same grid-cell caveat as FetchAsync above — lat/lng/radiusMeters are the rounded, padded
    // cache-grid values. locationRestriction is a hard filter on Google's side, but only against
    // that padded circle; SearchNearbyByTypeAsync still re-cuts by each real caller's own
    // exact radius after reading this cached (possibly shared) result.
    private async Task<List<FoundPlace>> FetchByTypeAsync(string placeType, double lat, double lng, int radiusMeters, CancellationToken cancellationToken)
    {
        var body = new
        {
            includedTypes = new[] { placeType },
            locationRestriction = new
            {
                circle = new
                {
                    center = new { latitude = lat, longitude = lng },
                    radius = (double)radiusMeters
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, NearbyUrl)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Goog-Api-Key", _options.PlacesApiKey);
        request.Headers.Add("X-Goog-FieldMask", "places.id,places.displayName,places.location");

        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("places", out var places))
        {
            return new List<FoundPlace>();
        }

        var results = new List<FoundPlace>(places.GetArrayLength());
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

            // locationRestriction (unlike searchText's locationBias) is a hard filter already
            // enforced server-side by Google against the padded grid-cell circle — no extra
            // prefilter needed here; SearchNearbyByTypeAsync does the real per-caller cut.
            results.Add(new FoundPlace(PlaceId(place), name, latEl.GetDouble(), lngEl.GetDouble()));
        }
        return DeduplicateByLocation(results, r => r.Lat, r => r.Lng, r => r.Name);
    }
}
