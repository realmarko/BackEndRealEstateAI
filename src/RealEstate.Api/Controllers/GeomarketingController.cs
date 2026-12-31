using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CsvHelper;
using CsvHelper.Configuration.Attributes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Npgsql;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

// Location-intelligence endpoints for the map's "opportunity analysis" tools (see
// map-view.component.ts). Read-only and open to anonymous visitors, same as browsing the map
// itself — rate-limited instead, since each call proxies a real request to an external API.
[ApiController]
[Route("api/geomarketing")]
[EnableRateLimiting("geomarketing")]
public class GeomarketingController : ControllerBase
{
    // Must stay in sync with the frontend's OPPORTUNITY_CATEGORIES (map-view.component.ts) —
    // without this, the endpoint would forward any caller-supplied text straight to INEGI,
    // turning this app's own token and rate-limit budget into a free, open DENUE search proxy
    // for anyone who finds the URL, not just the map feature this exists for.
    private static readonly HashSet<string> AllowedSearchTerms = new(StringComparer.OrdinalIgnoreCase) { "farmacia", "gimnasio", "oxxo", "gasolinera", "tienda 3b", "autozone", "bodega aurrera", "bodega aurrera express" };

    // Must stay in sync with the frontend's POI_CATEGORIES (map-view.component.ts) — same
    // "never forward caller-supplied text to a paid API" reasoning as AllowedSearchTerms above.
    // Categories here map to Google's own Places "type" (GooglePlacesService.SearchNearbyByTypeAsync,
    // a type-restricted Nearby Search) rather than a Text Search query string, because a Text
    // Search only matches a place whose name/description literally contains the given text — most
    // real "Colegio..."/"Instituto..." schools, or malls not literally named "Plaza...", would
    // otherwise disappear from the layer even though Google already classifies them under that
    // type. These are exactly the categories the old client-side call used with a placeType and no
    // keyword.
    private static readonly Dictionary<string, string> PoiCategoryTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["schools"] = "school",
        ["pharmacies"] = "pharmacy",
        ["gyms"] = "gym",
        ["hospitals"] = "hospital",
        ["malls"] = "shopping_mall",
        ["parks"] = "park",
        ["banks"] = "bank",
        ["gasStations"] = "gas_station",
        ["transitStops"] = "transit_station"
    };

    // Categories that need to single out one brand/keyword among a broader type (OXXO among
    // convenience stores, Chedraui among supermarkets, "guardería" among schools) — a type-only
    // Nearby Search can't filter by name, so these stay on Text Search
    // (GooglePlacesService.SearchNearbyAsync), same as before.
    private static readonly Dictionary<string, string> PoiCategoryQueries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["daycare"] = "guardería",
        ["sportsCenters"] = "centro deportivo",
        ["oxxo"] = "OXXO",
        ["walmart"] = "Walmart",
        ["chedraui"] = "Chedraui",
        ["chedrauiSelecto"] = "Chedraui Selecto",
        ["superChe"] = "Super Che",
        ["tiendas3b"] = "Tiendas 3B"
    };

    // Chain layers, keyed by their BusinessTypeCriteria.Key and served from DENUE (free). DENUE
    // matches loosely ("la comer" returns every restaurant around) and rejects an apostrophe, so
    // each chain has its own search term and a pattern its registered name must match.
    private static readonly Dictionary<string, (string Term, string NamePattern)> PoiChains = new(StringComparer.Ordinal)
    {
        ["autozone"] = ("autozone", @"AUTO ?ZONE"),
        ["aurrera"] = ("bodega aurrera", ChainNameFilter.BodegaAurreraPattern),
        ["aurreraExpress"] = ("bodega aurrera express", ChainNameFilter.AurreraExpressPattern),
        ["coppel"] = ("coppel", @"\bCOPPEL\b"),
        ["elektra"] = ("elektra", @"\b(ELEKTRA|EKT|MEGA)\b"),
        ["tiendas_neto"] = ("neto", @"^\d+ NETO\b|TIENDAS? NETO\b"),
        ["bara"] = ("bara", @"\bTIENDAS? BARA\b|^(\d+ )?BARA\b"),
        ["waldos"] = ("waldos", @"\bWALDO"),
        ["pharmacy_guadalajara"] = ("farmacias guadalajara", @"FARMACIAS? GUADALAJARA"),
        ["pharmacy_ahorro"] = ("del ahorro", @"FARMACIAS? DEL AHORRO"),
        ["pharmacy_similares"] = ("similares", @"FARMACIAS? (DE )?SIMILARES"),
        ["pharmacy_sanpablo"] = ("san pablo", @"SAN PABLO FARMACIA|FARMACIAS? SAN PABLO"),
        ["pizzeria_littlecaesars"] = ("little caesars", @"CAESARS"),
        ["pizzeria_dominos"] = ("dominos", @"\bDOMINO'?S\b"),
        ["supermarket_soriana"] = ("soriana", @"^SORIANA\b|SORIANA (HIPER|SUPER|MERCADO|EXPRESS)|MERCADO SORIANA"),
        ["supermarket_lacomer"] = ("la comer", @"\bLA COMER\b"),
        ["supermarket_fresko"] = ("fresko", @"\bFRESKO\b"),
        ["supermarket_citymarket"] = ("city market", @"\bCITY MARKET\b")
    };

    // DENUE's own maximum search radius.
    private const int MaxDenueRadiusMeters = 5000;

    private static readonly GeoJsonWriter GeoJsonWriter = new();

    // Static reference data (states never change at all; the municipality catalog only grows
    // via an admin import, not live traffic) — long TTL just bounds a cold-start/stale-data
    // worst case, same reasoning as LandUseCategoriesController's cache.
    private const string StatesCacheKey = "geomarketing:states";
    private const string MunicipalitiesCacheKey = "geomarketing:municipalities";
    private static readonly TimeSpan ReferenceDataCacheDuration = TimeSpan.FromHours(24);

    private readonly IDenueService _denueService;
    private readonly IGooglePlacesService _placesService;
    private readonly IPopulationDensityService _populationDensityService;
    private readonly IAppreciationPotentialService _appreciationPotentialService;
    private readonly IOportunidadService _oportunidadService;
    private readonly IOportunidadSettingsProvider _oportunidadSettingsProvider;
    private readonly IOportunidadSignalCalculator _oportunidadSignalCalculator;
    private readonly ApplicationDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GeomarketingController> _logger;
    private readonly IServiceScopeFactory _scopeFactory;

    public GeomarketingController(
        IDenueService denueService,
        IGooglePlacesService placesService,
        IPopulationDensityService populationDensityService,
        IAppreciationPotentialService appreciationPotentialService,
        IOportunidadService oportunidadService,
        IOportunidadSettingsProvider oportunidadSettingsProvider,
        IOportunidadSignalCalculator oportunidadSignalCalculator,
        ApplicationDbContext db,
        IMemoryCache cache,
        ILogger<GeomarketingController> logger,
        IServiceScopeFactory scopeFactory)
    {
        _denueService = denueService;
        _placesService = placesService;
        _populationDensityService = populationDensityService;
        _appreciationPotentialService = appreciationPotentialService;
        _oportunidadService = oportunidadService;
        _oportunidadSettingsProvider = oportunidadSettingsProvider;
        _oportunidadSignalCalculator = oportunidadSignalCalculator;
        _db = db;
        _cache = cache;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    private static JsonElement ToGeoJsonElement(Geometry geometry)
    {
        using var doc = JsonDocument.Parse(GeoJsonWriter.Write(geometry));
        return doc.RootElement.Clone();
    }

    // GET /api/geomarketing/nearby-schools?lat=19.04&lng=-98.20 — public, same reasoning as every
    // other endpoint in this controller. Moved server-side 2026-12-09 from a client-side
    // google.maps.places.PlacesService call that ran uncached, in the visitor's own browser, on
    // every single listing-detail page view (ListingDetailComponent's own searchNearbySchools) —
    // Places is billed per request, so that was paying for the same nearby-schools lookup over and
    // over for the same popular listings. Query is hardcoded to "school", not caller-supplied
    // (unlike business-density's AllowedSearchTerms safelist above) — a paid API proxy should never
    // accept an arbitrary search term from the client at all.
    [RejectExpiredToken]
    // Every call is billed now that nothing is stored.
    [EnableRateLimiting("geomarketing")]
    [HttpGet("nearby-schools")]
    public async Task<ActionResult<List<NearbySchoolDto>>> NearbySchools([FromQuery] double lat, [FromQuery] double lng, CancellationToken cancellationToken)
    {
        const int radiusMeters = 2000;
        // An empty list would read as "there are no schools".
        if (!_placesService.IsEnabled)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Google Places was not asked." });
        var places = await _placesService.SearchNearbyWithDetailsAsync("school", lat, lng, radiusMeters, cancellationToken);

        var schools = places
            .Select(p => new NearbySchoolDto
            {
                Name = p.Name,
                Vicinity = p.Address,
                Rating = p.Rating,
                DistanceKm = GeoFactory.DistanceMeters(lat, lng, p.Lat, p.Lng) / 1000.0
            })
            .OrderBy(s => s.DistanceKm)
            .Take(5)
            .ToList();

        return Ok(schools);
    }

    // GET /api/geomarketing/business-density?searchTerm=farmacia&lat=19.04&lng=-98.20&radiusMeters=1000
    // Counts INEGI DENUE-registered businesses matching searchTerm within radiusMeters of the
    // point — official-registry counterpart to (not a replacement for) the frontend's own
    // Google Places Nearby Search, which the caller combines with this result.
    [HttpGet("business-density")]
    public async Task<ActionResult<BusinessDensityDto>> BusinessDensity(
        [FromQuery] string searchTerm,
        [FromQuery] double lat,
        [FromQuery] double lng,
        [FromQuery] int radiusMeters)
    {
        if (string.IsNullOrWhiteSpace(searchTerm) || !AllowedSearchTerms.Contains(searchTerm))
            return BadRequest(new { message = "searchTerm is not a supported business category." });

        var latLngError = GeoValidation.ValidateLatLng(lat, lng);
        if (latLngError is not null) return BadRequest(new { message = latLngError });

        // Same upper bound as the frontend's own opportunity-analysis radius, generously
        // doubled — nothing legitimate needs a much wider single query, and DENUE's result set
        // (and this endpoint's response time) grows with the search area.
        if (radiusMeters is <= 0 or > 5000)
            return BadRequest(new { message = "radiusMeters must be between 1 and 5000." });

        try
        {
            var found = await _denueService.ListChainAsync(searchTerm, lat, lng, radiusMeters);
            return Ok(new BusinessDensityDto
            {
                Count = found.Count,
                VerifiedCount = found.Count(VerifiedStores.IsVerified),
                Places = found.Select(e => new PoiPlaceDto { Name = e.Name, Lat = e.Lat, Lng = e.Lng }).ToList()
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            // Expected until a real DENUE token replaces DenueOptions' CHANGE_ME placeholder
            // (INEGI's API rejects an invalid token), and possible any time INEGI's service
            // itself is unreachable or returns something other than the documented result array
            // — the caller falls back to its own Places-only count either way, so this never
            // needs to be more than a 502 and a log line.
            _logger.LogError(ex, "DENUE lookup failed for {SearchTerm} at {Lat},{Lng}", searchTerm, lat, lng);
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Could not reach INEGI DENUE right now." });
        }
    }

    // GET /api/geomarketing/places-count?searchTerm=oxxo&lat=19.04&lng=-98.20&radiusMeters=500
    // Google Places count for the "opportunity analysis" tool's own fallback/companion source
    // (map-view.component.ts's analyzeOpportunity calls this alongside business-density above,
    // not only when DENUE fails) — proxied through our own backend instead of a client-side
    // google.maps.places.PlacesService.nearbySearch call. Found 2026-12-13: that ran uncached, in
    // every visitor's own browser, on every single radius-click, the same billed-API gap already
    // fixed once for nearby-schools (2026-12-09) — GooglePlacesService.SearchNearbyAsync's own
    // 30-day cache now covers this the same way.
    [Authorize]
    [HttpGet("places-count")]
    public async Task<ActionResult<BusinessDensityDto>> PlacesCount(
        [FromQuery] string searchTerm,
        [FromQuery] double lat,
        [FromQuery] double lng,
        [FromQuery] int radiusMeters,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(searchTerm) || !AllowedSearchTerms.Contains(searchTerm))
            return BadRequest(new { message = "searchTerm is not a supported business category." });

        var latLngError = GeoValidation.ValidateLatLng(lat, lng);
        if (latLngError is not null) return BadRequest(new { message = latLngError });

        if (radiusMeters is <= 0 or > 5000)
            return BadRequest(new { message = "radiusMeters must be between 1 and 5000." });

        try
        {
            // Text search, like the commercial analysis and the opportunity score, so all three
            // count the same places.
            var google = ChainNameFilter.Apply(searchTerm, await _placesService.SearchNearbyAsync(searchTerm, lat, lng, radiusMeters, cancellationToken));
            // Without Google an empty answer only means "nothing stored", never "no competitors".
            if (google.Count == 0 && !_placesService.IsEnabled)
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Google Places was not asked." });

            var all = VerifiedStores.DropDuplicates(google.Concat(await VerifiedNearbyAsync(searchTerm, lat, lng, radiusMeters, cancellationToken)).ToList());
            return Ok(new BusinessDensityDto
            {
                Count = all.Count,
                Places = all.Select(e => new PoiPlaceDto { Name = e.Name, Lat = e.Lat, Lng = e.Lng }).ToList()
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogError(ex, "Places count lookup failed for {SearchTerm} at {Lat},{Lng}", searchTerm, lat, lng);
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Could not reach Google Places right now." });
        }
    }

    // The hand-verified stores count alongside Google's. They come merged with DENUE's own, which
    // this caller has already asked for; if DENUE is down, Google's answer still goes out.
    private async Task<List<DenueEstablishment>> VerifiedNearbyAsync(string searchTerm, double lat, double lng, int radiusMeters, CancellationToken cancellationToken)
    {
        try
        {
            var found = await _denueService.ListChainAsync(searchTerm, lat, lng, radiusMeters, cancellationToken);
            return found.Where(VerifiedStores.IsVerified).ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Verified stores lookup failed for {SearchTerm} at {Lat},{Lng}", searchTerm, lat, lng);
            return [];
        }
    }

    // GET /api/geomarketing/poi-category?category=oxxo&lat=19.04&lng=-98.20&radiusMeters=3000
    // Markers for one of the map's POI checklist categories (map-view.component.ts's
    // togglePoiCategory) — proxied the same way as places-count above, replacing a client-side
    // google.maps.places.PlacesService.nearbySearch call that ran uncached on every checkbox
    // toggle. `radiusMeters` replaces the old viewport-rectangle bounds filter (Places' own
    // circle/radius search can't take an arbitrary rectangle) — the caller derives a circle from
    // its own current viewport, already clamped client-side to MaxPoiCategoryRadiusMeters.
    [RejectExpiredToken]
    [HttpGet("poi-category")]
    public async Task<ActionResult<List<PoiPlaceDto>>> PoiCategory(
        [FromQuery] string category,
        [FromQuery] double lat,
        [FromQuery] double lng,
        [FromQuery] int radiusMeters,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(category))
            return BadRequest(new { message = "category is not a supported POI layer." });

        var latLngError = GeoValidation.ValidateLatLng(lat, lng);
        if (latLngError is not null) return BadRequest(new { message = latLngError });

        // 50000 is Google's own hard maximum for a circle radius on both searchText's
        // locationBias and searchNearby's locationRestriction — a wider value would be rejected
        // by Google itself before this cap ever mattered, not an arbitrary cost-control choice
        // like business-density's own 5000 cap above.
        if (radiusMeters is <= 0 or > 50000)
            return BadRequest(new { message = "radiusMeters must be between 1 and 50000." });

        // The layers Google answers are for registered users; the DENUE chains are free and public.
        if (!PoiChains.ContainsKey(category) && User?.Identity?.IsAuthenticated != true)
            return Unauthorized();

        try
        {
            List<DenueEstablishment> results;
            if (PoiCategoryTypes.TryGetValue(category, out var placeType))
                results = await _placesService.SearchNearbyByTypeAsync(placeType, lat, lng, radiusMeters, cancellationToken);
            else if (PoiCategoryQueries.TryGetValue(category, out var query))
                results = ChainNameFilter.Apply(query, await _placesService.SearchNearbyAsync(query, lat, lng, radiusMeters, cancellationToken));
            else if (PoiChains.TryGetValue(category, out var chain))
            {
                var found = await _denueService.ListNearbyAsync(chain.Term, lat, lng, Math.Min(radiusMeters, MaxDenueRadiusMeters), cancellationToken);
                results = found.Where(e => Regex.IsMatch(e.Name, chain.NamePattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToList();
            }
            else
                return BadRequest(new { message = "category is not a supported POI layer." });

            return Ok(results.Select(r => new PoiPlaceDto { Name = r.Name, Lat = r.Lat, Lng = r.Lng }).ToList());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogError(ex, "POI category lookup failed for {Category} at {Lat},{Lng}", category, lat, lng);
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Could not look up businesses right now." });
        }
    }

    // GET /api/geomarketing/population-density?lat=19.04&lng=-98.20
    // Looks up the real 2020-census population of the INEGI AGEB (their smallest census
    // geography) containing the point — official demographic counterpart to business-density
    // above. Returns 404 for a point outside any imported AGEB, which today means outside
    // Puebla state (the only one imported so far) rather than a genuine error.
    // Its own rate-limit policy, not "geomarketing": this queries our own indexed Postgres data,
    // not INEGI's DENUE quota, so it has no reason to share (and halve) that budget.
    [HttpGet("population-density")]
    [EnableRateLimiting("population-density")]
    public async Task<ActionResult<PopulationDensityDto>> PopulationDensity(
        [FromQuery] double lat,
        [FromQuery] double lng,
        CancellationToken cancellationToken)
    {
        var latLngError = GeoValidation.ValidateLatLng(lat, lng);
        if (latLngError is not null) return BadRequest(new { message = latLngError });

        try
        {
            var result = await _populationDensityService.GetAsync(lat, lng, cancellationToken: cancellationToken);
            return result is null
                ? NotFound(new { message = "No population data covers this location yet." })
                : Ok(result);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            // Unlike "not found" (a normal, expected result for anywhere outside the imported
            // states), this is the query itself failing — connection-pool exhaustion, a timeout,
            // or a malformed AGEB polygon from the import tripping PostGIS. The frontend already
            // treats any error here as "population unavailable" (see searchPopulationDensity's
            // .catch), so surfacing it as a 500 with a log line — not letting it bubble up as an
            // unhandled exception — matches business-density's own failure-handling shape.
            _logger.LogError(ex, "Population-density lookup failed at {Lat},{Lng}", lat, lng);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not look up population data right now." });
        }
    }

    // GET /api/geomarketing/appreciation-potential-at-point?lat=19.04&lng=-98.20 — same AGEB
    // lookup as population-density above, but returns the 2-year appreciation-potential score
    // instead of population/socioeconomic data. Single-point counterpart to the bbox
    // appreciation-potential endpoint below, for callers (like the listing-comparison page) that
    // only need one property's location, not a whole map viewport. Shares the "geomarketing"
    // policy, not "population-density": same reasoning as the bbox endpoint — ScoreAgebAsync can
    // trigger a live Overpass call internally, unlike population-density's pure-Postgres lookup.
    [HttpGet("appreciation-potential-at-point")]
    [EnableRateLimiting("geomarketing")]
    public async Task<ActionResult<AppreciationPotentialAtPointDto>> GetAppreciationPotentialAtPoint(
        [FromQuery] double lat,
        [FromQuery] double lng,
        CancellationToken cancellationToken)
    {
        var latLngError = GeoValidation.ValidateLatLng(lat, lng);
        if (latLngError is not null) return BadRequest(new { message = latLngError });

        try
        {
            var point = GeoFactory.Instance.CreatePoint(new Coordinate(lng, lat));
            var ageb = await _db.AgebPopulations.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Boundary.Contains(point), cancellationToken);

            if (ageb is null)
                return NotFound(new { message = "No appreciation data covers this location yet." });

            var scored = await ScoreAgebSafelyAsync(ageb, cancellationToken);
            return Ok(new AppreciationPotentialAtPointDto { Score = scored.Score, Explanations = scored.Explanations });
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Appreciation-potential-at-point lookup failed at {Lat},{Lng}", lat, lng);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not look up appreciation potential right now." });
        }
    }

    // Fixed radius for the DENUE "todos" call below — NOT scaled to the drawn shape's size.
    // Empirically, INEGI's own "todos" (every business, not one category) condition reliably times
    // out past roughly this radius (confirmed live: 500m succeeded with a real count, 1000m+ it
    // failed every time) — unlike a single-category search (farmacia, oxxo, ...), which stays fast
    // at radii in the thousands of meters because far fewer establishments match. So this counts
    // businesses only in a small circle at the drawn shape's centroid, never across the whole
    // (possibly much larger) drawn area — the frontend's own copy must say so explicitly, so a
    // visitor who draws a big area never reads BusinessCount as covering all of it.
    private const int AreaDemographicsBusinessRadiusMeters = 450;

    // POST /api/geomarketing/area-demographics — the freehand-drawn shape's population and
    // business-count counterpart to ListingsController's CMA endpoint (same request shape: the
    // drawn polygon's points), for the map's "Datos demográficos" button on that same result
    // badge. Population comes from our own AGEB table and covers the whole drawn shape (an exact
    // polygon query); the business count comes from a live DENUE "todos" call at the shape's
    // centroid only, within AreaDemographicsBusinessRadiusMeters — see that constant's comment for
    // why it can't scale to the drawn shape's own size the way the population figure does.
    [HttpPost("area-demographics")]
    [EnableRateLimiting("geomarketing")]
    public async Task<ActionResult<AreaDemographicsDto>> AreaDemographics(AreaDemographicsRequestDto dto, CancellationToken cancellationToken)
    {
        if (dto.Points.Count < 3)
            return BadRequest(new { message = "At least 3 points are required to define an area." });
        if (dto.Points.Count > 500)
            return BadRequest(new { message = "Area has too many points (max 500)." });

        foreach (var point in dto.Points)
        {
            var latLngError = GeoValidation.ValidateLatLng(point.Lat, point.Lng);
            if (latLngError is not null) return BadRequest(new { message = latLngError });
        }

        Polygon area;
        try
        {
            area = GeoFactory.CreatePolygon(dto.Points.Select(p => (p.Lat, p.Lng)).ToList());
        }
        catch (ArgumentException)
        {
            return BadRequest(new { message = "The drawn area isn't a valid shape — try redrawing it." });
        }

        // Same self-intersection repair as ListingsController.Cma — a real mouse-drawn freehand
        // shape very commonly has a minor wobble that trips GEOS's strict validity rules.
        Geometry repairedArea = area;
        if (!area.IsValid)
        {
            repairedArea = area.Buffer(0);
            if (repairedArea.IsEmpty || !repairedArea.IsValid)
                return BadRequest(new { message = "The drawn area isn't a valid shape — try redrawing it." });
        }

        try
        {
            var agebs = await _db.AgebPopulations.AsNoTracking()
                .Where(a => a.Boundary.Intersects(repairedArea))
                .ToListAsync(cancellationToken);

            var areaSqM = GeoFactory.ApproxAreaSqM(repairedArea);
            var centroid = repairedArea.Centroid;

            int? businessCount;
            try
            {
                businessCount = await _denueService.CountNearbyAsync("todos", centroid.Y, centroid.X, AreaDemographicsBusinessRadiusMeters, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                // Same reasoning as BusinessDensity above: expected until a real DENUE token
                // replaces the placeholder, or whenever INEGI itself is unreachable — the
                // population half of this response is still useful on its own, so this degrades
                // to a null count instead of failing the whole request.
                _logger.LogWarning(ex, "DENUE 'todos' lookup failed for area-demographics at centroid {Lat},{Lng}", centroid.Y, centroid.X);
                businessCount = null;
            }

            return Ok(new AreaDemographicsDto
            {
                EstimatedPopulation = agebs.Count > 0 ? agebs.Sum(a => a.Population) : null,
                AgebCount = agebs.Count,
                CensusYear = agebs.Count > 0 ? agebs[0].CensusYear : null,
                BusinessCount = businessCount,
                BusinessRadiusMeters = AreaDemographicsBusinessRadiusMeters,
                AreaSqKm = areaSqM / 1_000_000.0
            });
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Area-demographics lookup failed");
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load area demographics right now." });
        }
    }

    // GET /api/geomarketing/municipalities — small, static-ish list (217 rows for Puebla today),
    // meant for a client-side dropdown/autocomplete — the frontend fetches this once and caches
    // it, so no pagination.
    // Own rate-limit policy, same reasoning as population-density above: this is our own indexed
    // Postgres data, not INEGI's DENUE quota, so it shouldn't share (and shrink) that budget.
    [HttpGet("municipalities")]
    [EnableRateLimiting("population-density")]
    public async Task<ActionResult<List<MunicipalityListItemDto>>> ListMunicipalities(CancellationToken cancellationToken)
    {
        try
        {
            var municipalities = await _cache.GetOrCreateAsync(MunicipalitiesCacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = ReferenceDataCacheDuration;
                return await _db.MunicipalBoundaries
                    .AsNoTracking()
                    .OrderBy(m => m.Name)
                    .Select(m => new MunicipalityListItemDto { Cvegeo = m.Cvegeo, Name = m.Name, StateName = m.StateName })
                    .ToListAsync(cancellationToken);
            });

            return Ok(municipalities);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to list municipalities");
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load municipalities right now." });
        }
    }

    // GET /api/geomarketing/states — all 32 Mexican states, for the listing form's State field.
    // Static reference data (seeded once, see the AddMexicanStates migration), unlike
    // MunicipalBoundaries which only has real municipio/city data imported for Puebla so far —
    // this lets the form offer every state even where there's no city catalog behind it yet.
    [HttpGet("states")]
    [EnableRateLimiting("population-density")]
    public async Task<ActionResult<List<StateListItemDto>>> ListStates(CancellationToken cancellationToken)
    {
        try
        {
            var states = await _cache.GetOrCreateAsync(StatesCacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = ReferenceDataCacheDuration;
                return await _db.MexicanStates
                    .AsNoTracking()
                    .OrderBy(s => s.Name)
                    .Select(s => new StateListItemDto { Code = s.Code, Name = s.Name })
                    .ToListAsync(cancellationToken);
            });

            return Ok(states);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to list states");
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load states right now." });
        }
    }

    // GET /api/geomarketing/municipalities/{cvegeo}/boundary — the polygon a visitor selected
    // from ListMunicipalities, as GeoJSON, for the frontend to draw as a google.maps.Polygon and
    // filter listings against client-side (see map-view.component.ts).
    [HttpGet("municipalities/{cvegeo}/boundary")]
    [EnableRateLimiting("population-density")]
    public async Task<ActionResult<MunicipalityBoundaryDto>> GetMunicipalityBoundary(string cvegeo, CancellationToken cancellationToken)
    {
        try
        {
            var municipality = await _db.MunicipalBoundaries.AsNoTracking()
                .FirstOrDefaultAsync(m => m.Cvegeo == cvegeo, cancellationToken);
            if (municipality is null) return NotFound(new { message = "No municipality with this cvegeo." });

            return Ok(new MunicipalityBoundaryDto
            {
                Cvegeo = municipality.Cvegeo,
                Name = municipality.Name,
                Boundary = ToGeoJsonElement(municipality.Boundary)
            });
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to load boundary for municipality {Cvegeo}", cvegeo);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load this municipality's boundary right now." });
        }
    }

    // Bounds the /agebs query's result size — roughly the extent of the whole state, comfortably
    // above any real map viewport, but not so large that a caller can force a near-total scan of
    // Puebla's ~2,503 AGEBs (each with full boundary geometry) in a single request.
    private const double MaxAgebBoundsSpanDegrees = 2.0;

    // GET /api/geomarketing/agebs?swLat=&swLng=&neLat=&neLng= — AGEBs intersecting the given
    // viewport, for the map's optional "zonas censales" layer (see map-view.component.ts).
    // Scoped to the current viewport rather than all AGEBs at once — the state has 2,503 of them,
    // most never visible at once.
    // Own rate-limit policy, same reasoning as population-density above: this is our own indexed
    // Postgres data, not INEGI's DENUE quota — and unlike that endpoint, the frontend refetches
    // this on every pan/zoom while the layer is on, so sharing "geomarketing"'s budget would let
    // a visitor panning around the map starve their own (or a NAT-neighbor's) DENUE lookups.
    [HttpGet("agebs")]
    [EnableRateLimiting("population-density")]
    public async Task<ActionResult<List<AgebBoundaryDto>>> ListAgebsInBounds(
        [FromQuery] double swLat,
        [FromQuery] double swLng,
        [FromQuery] double neLat,
        [FromQuery] double neLng,
        CancellationToken cancellationToken)
    {
        if (!GeoValidation.IsValidLat(swLat)) return BadRequest(new { message = "swLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLat(neLat)) return BadRequest(new { message = "neLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLng(swLng)) return BadRequest(new { message = "swLng must be a finite number between -180 and 180." });
        if (!GeoValidation.IsValidLng(neLng)) return BadRequest(new { message = "neLng must be a finite number between -180 and 180." });
        if (swLat >= neLat) return BadRequest(new { message = "swLat must be less than neLat." });
        if (swLng >= neLng) return BadRequest(new { message = "swLng must be less than neLng." });
        if (neLat - swLat > MaxAgebBoundsSpanDegrees || neLng - swLng > MaxAgebBoundsSpanDegrees)
            return BadRequest(new { message = $"Bounding box must not exceed {MaxAgebBoundsSpanDegrees} degrees in either dimension." });

        var bbox = GeoFactory.CreateBoundingBox(swLat, swLng, neLat, neLng);

        try
        {
            var agebs = await _db.AgebPopulations.AsNoTracking()
                .Where(a => a.Boundary.Intersects(bbox))
                .ToListAsync(cancellationToken);

            var result = agebs.Select(a => new AgebBoundaryDto
            {
                Cvegeo = a.Cvegeo,
                Boundary = ToGeoJsonElement(a.Boundary),
                EstimatedSocioeconomicLevel = a.EstimatedSocioeconomicLevel?.ToString()
            }).ToList();

            return Ok(result);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to list AGEBs in bounds {SwLat},{SwLng} - {NeLat},{NeLng}", swLat, swLng, neLat, neLng);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load census zones right now." });
        }
    }

    // GET /api/geomarketing/roads?swLat=&swLng=&neLat=&neLng= — principal/secondary roads inside
    // the viewport, for the "Vialidades principales y secundarias" map layer (map-view.component.ts).
    // Same colors/classification as the viability report's own road legend
    // (ViabilityReportPageComponent.ROAD_LINE_STYLES) — just drawn across a whole viewport instead
    // of around one property. Backed by our own database/data-imports/vialidades-principales/
    // import (INEGI's Marco Geoestadístico "ejes de vialidad" layer) rather than live Overpass
    // calls — same reasoning and same 2.0° cap as the AGEB-backed endpoints above, now that this
    // reads an internal, indexed table instead of a free, rate-limited external API. Only
    // Puebla/Tlaxcala/Querétaro are imported (see that folder's README) — a viewport over any
    // other state returns an empty list, same as the AGEB layer's own coverage gap.
    // Our own table only, so it takes the same budget as /agebs, not the one that guards DENUE.
    [HttpGet("roads")]
    [EnableRateLimiting("population-density")]
    public async Task<ActionResult<List<RoadSegmentDto>>> GetRoads(
        [FromQuery] double swLat,
        [FromQuery] double swLng,
        [FromQuery] double neLat,
        [FromQuery] double neLng,
        CancellationToken cancellationToken)
    {
        if (!GeoValidation.IsValidLat(swLat)) return BadRequest(new { message = "swLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLat(neLat)) return BadRequest(new { message = "neLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLng(swLng)) return BadRequest(new { message = "swLng must be a finite number between -180 and 180." });
        if (!GeoValidation.IsValidLng(neLng)) return BadRequest(new { message = "neLng must be a finite number between -180 and 180." });
        if (swLat >= neLat) return BadRequest(new { message = "swLat must be less than neLat." });
        if (swLng >= neLng) return BadRequest(new { message = "swLng must be less than neLng." });

        if (neLat - swLat > MaxAgebBoundsSpanDegrees || neLng - swLng > MaxAgebBoundsSpanDegrees)
            return BadRequest(new { message = "Area too large for this layer — zoom in further." });

        var bbox = GeoFactory.CreateBoundingBox(swLat, swLng, neLat, neLng);

        try
        {
            var segments = await _db.RoadNetworkSegments.AsNoTracking()
                .Where(r => r.Path.Intersects(bbox))
                .ToListAsync(cancellationToken);

            return segments.Select(r => new RoadSegmentDto
            {
                Name = r.Name,
                Classification = r.Classification,
                Geometry = r.Path.Coordinates.Select(c => new LatLngDto { Lat = c.Y, Lng = c.X }).ToList()
            }).ToList();
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to fetch roads in bounds {SwLat},{SwLng} - {NeLat},{NeLng}", swLat, swLng, neLat, neLng);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "No se pudo cargar la capa de vialidades en este momento." });
        }
    }

    // Bounds how many AGEBs (and therefore how many DENUE calls) one request can trigger — the
    // opt-in competitor-density map layer is explicitly "on demand, with a limit" (not an
    // automatic on-pan layer like the plain AGEB/socioeconomic one above), so this caps a single
    // click's cost instead of silently truncating or quietly burning the DENUE budget.
    private const int MaxCompetitorDensityAgebs = 40;

    // GET /api/geomarketing/competitor-density?searchTerm=farmacia&radiusMeters=1000&swLat=...
    // Same AGEBs as /agebs above, each colored by a DENUE competitor count at its centroid
    // instead of by socioeconomic level — the "mapa de color competitivo" layer, toggled on by
    // the visitor (see map-view.component.ts), not refetched automatically on every pan. Each
    // AGEB's own DenueService.CountNearbyAsync call is already cached 24h, so re-opening the same
    // area a second time is effectively free; only a genuinely new area pays the real DENUE cost.
    [HttpGet("competitor-density")]
    [EnableRateLimiting("geomarketing")]
    public async Task<ActionResult<List<AgebCompetitorDensityDto>>> GetCompetitorDensity(
        [FromQuery] string searchTerm,
        [FromQuery] int radiusMeters,
        [FromQuery] double swLat,
        [FromQuery] double swLng,
        [FromQuery] double neLat,
        [FromQuery] double neLng,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(searchTerm) || !AllowedSearchTerms.Contains(searchTerm))
            return BadRequest(new { message = "searchTerm is not a supported business category." });
        if (radiusMeters is <= 0 or > 5000)
            return BadRequest(new { message = "radiusMeters must be between 1 and 5000." });
        if (!GeoValidation.IsValidLat(swLat)) return BadRequest(new { message = "swLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLat(neLat)) return BadRequest(new { message = "neLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLng(swLng)) return BadRequest(new { message = "swLng must be a finite number between -180 and 180." });
        if (!GeoValidation.IsValidLng(neLng)) return BadRequest(new { message = "neLng must be a finite number between -180 and 180." });
        if (swLat >= neLat) return BadRequest(new { message = "swLat must be less than neLat." });
        if (swLng >= neLng) return BadRequest(new { message = "swLng must be less than neLng." });
        if (neLat - swLat > MaxAgebBoundsSpanDegrees || neLng - swLng > MaxAgebBoundsSpanDegrees)
            return BadRequest(new { message = $"Bounding box must not exceed {MaxAgebBoundsSpanDegrees} degrees in either dimension." });

        var bbox = GeoFactory.CreateBoundingBox(swLat, swLng, neLat, neLng);

        try
        {
            var agebs = await _db.AgebPopulations.AsNoTracking()
                .Where(a => a.Boundary.Intersects(bbox))
                .ToListAsync(cancellationToken);

            if (agebs.Count > MaxCompetitorDensityAgebs)
                return BadRequest(new { message = $"Too many census zones in view ({agebs.Count}) — zoom in further to use the competitor-density layer (max {MaxCompetitorDensityAgebs})." });

            var countTasks = agebs.Select(async a =>
            {
                var centroid = a.Boundary.Centroid;
                try
                {
                    return (int?)(await _denueService.ListChainAsync(searchTerm, centroid.Y, centroid.X, radiusMeters, cancellationToken)).Count;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
                {
                    _logger.LogWarning(ex, "DENUE competitor-density lookup failed for AGEB {Cvegeo}", a.Cvegeo);
                    return null;
                }
            });
            var counts = await Task.WhenAll(countTasks);

            var result = agebs.Select((a, i) => new AgebCompetitorDensityDto
            {
                Cvegeo = a.Cvegeo,
                Boundary = ToGeoJsonElement(a.Boundary),
                CompetitorCount = counts[i]
            }).ToList();

            return Ok(result);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to compute competitor density in bounds {SwLat},{SwLng} - {NeLat},{NeLng}", swLat, swLng, neLat, neLng);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load competitor density right now." });
        }
    }

    // Own cap, not shared with MaxCompetitorDensityAgebs — this layer's per-AGEB cost (up to 2
    // live Overpass calls) is a different driver than that one's (1 DENUE call), so the two
    // should be tunable independently even though they start at similar values. Deliberately
    // tighter than that one: with AppreciationPotentialService's 8-wide concurrency gate, this
    // many AGEBs take at most ceil(16/8)=2 "waves", each bounded to
    // AppreciationPotentialService.ConnectivitySignalTimeout (6s) worst case — keeps the whole
    // request comfortably under both api-dev/api's CloudFront OriginReadTimeout (30-60s) and
    // dev's single-instance nginx, instead of letting a slow Overpass day push a 3+-wave batch
    // past either.
    private const int MaxAppreciationPotentialAgebs = 16;

    // GET /api/geomarketing/appreciation-potential?swLat=&swLng=&neLat=&neLng= — same AGEBs as
    // /agebs, each scored for 2-year appreciation potential by AppreciationPotentialService (new
    // developments, socioeconomic convergence, connectivity, own listing price momentum). Shares
    // "geomarketing"'s rate-limit budget like competitor-density: each AGEB can trigger a live
    // Overpass call internally, so it is not the cheap own-Postgres-only shape that earns the
    // "population-density" policy.
    [HttpGet("appreciation-potential")]
    [EnableRateLimiting("geomarketing")]
    public async Task<ActionResult<List<AppreciationPotentialDto>>> GetAppreciationPotential(
        [FromQuery] double swLat,
        [FromQuery] double swLng,
        [FromQuery] double neLat,
        [FromQuery] double neLng,
        CancellationToken cancellationToken)
    {
        if (!GeoValidation.IsValidLat(swLat)) return BadRequest(new { message = "swLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLat(neLat)) return BadRequest(new { message = "neLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLng(swLng)) return BadRequest(new { message = "swLng must be a finite number between -180 and 180." });
        if (!GeoValidation.IsValidLng(neLng)) return BadRequest(new { message = "neLng must be a finite number between -180 and 180." });
        if (swLat >= neLat) return BadRequest(new { message = "swLat must be less than neLat." });
        if (swLng >= neLng) return BadRequest(new { message = "swLng must be less than neLng." });
        if (neLat - swLat > MaxAgebBoundsSpanDegrees || neLng - swLng > MaxAgebBoundsSpanDegrees)
            return BadRequest(new { message = $"Bounding box must not exceed {MaxAgebBoundsSpanDegrees} degrees in either dimension." });

        var bbox = GeoFactory.CreateBoundingBox(swLat, swLng, neLat, neLng);

        try
        {
            var agebs = await _db.AgebPopulations.AsNoTracking()
                .Where(a => a.Boundary.Intersects(bbox))
                .ToListAsync(cancellationToken);

            if (agebs.Count > MaxAppreciationPotentialAgebs)
                return BadRequest(new { message = $"Too many census zones in view ({agebs.Count}) — zoom in further to use the appreciation-potential layer (max {MaxAppreciationPotentialAgebs})." });

            // Parallel, like competitor-density's DENUE calls below — safe here because
            // AppreciationPotentialService opens its own short-lived DbContext per AGEB via
            // IDbContextFactory instead of sharing this controller's request-scoped one (actual
            // concurrency is further capped inside the service — see its ConcurrencyGate). Each
            // AGEB is scored through ScoreAgebSafelyAsync, not the service directly: a single
            // malformed AGEB boundary tripping PostGIS would otherwise fault the whole
            // Task.WhenAll and 500 the entire viewport instead of degrading just that one AGEB,
            // same reasoning as the per-AGEB try/catch in GetCompetitorDensity below.
            var scoreTasks = agebs.Select(a => ScoreAgebSafelyAsync(a, cancellationToken));
            var scores = await Task.WhenAll(scoreTasks);

            var result = agebs.Select((a, i) => new AppreciationPotentialDto
            {
                Cvegeo = a.Cvegeo,
                Boundary = ToGeoJsonElement(a.Boundary),
                Score = scores[i].Score,
                Explanations = scores[i].Explanations
            }).ToList();

            return Ok(result);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to compute appreciation potential in bounds {SwLat},{SwLng} - {NeLat},{NeLng}", swLat, swLng, neLat, neLng);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load appreciation potential right now." });
        }
    }

    private async Task<AppreciationPotentialDto> ScoreAgebSafelyAsync(AgebPopulation ageb, CancellationToken cancellationToken)
    {
        try
        {
            return await _appreciationPotentialService.ScoreAgebAsync(ageb, cancellationToken);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or HttpRequestException)
        {
            _logger.LogWarning(ex, "Appreciation-potential scoring failed for AGEB {Cvegeo}", ageb.Cvegeo);
            return new AppreciationPotentialDto { Cvegeo = ageb.Cvegeo, Score = null, Explanations = new List<string>() };
        }
    }

    // Same per-AGEB cap as appreciation-potential — OportunidadService's own per-AGEB cost (one
    // AgebNeighborhood lookup plus one DENUE call) is comparable in shape, not identical, so this
    // stays its own constant instead of reusing MaxAppreciationPotentialAgebs.
    private const int MaxOportunidadAgebs = 16;

    // GET /api/geomarketing/oportunidad/available-giros — public (same anonymous access as the
    // rest of this controller): which BusinessTypeCriteria.Key values already have a region-wide
    // OportunidadRecomputeService run behind them. The map's giro picker uses this to hide a giro
    // that would otherwise silently fall back to the live, viewport-scoped percentile. Filters on
    // DemandaPercentil (same condition GetOportunidad's precomputed branch and ExportOportunidad
    // already require) because the recompute is now batched/resumable (2026-12-08) — a giro gets
    // its first OportunidadScore rows as soon as its first 100-AGEB batch commits, well before the
    // run finishes, and every row stays DemandaPercentil == null until FinishRunAsync's final
    // ranking pass. Without this filter, a giro mid-run would show as "available" in the picker
    // while every actual read of it still fell back to the live calculation underneath.
    [HttpGet("oportunidad/available-giros")]
    [EnableRateLimiting("population-density")]
    public async Task<ActionResult<List<string>>> GetAvailableOportunidadGiros(CancellationToken cancellationToken)
    {
        var keys = await _db.OportunidadScores
            .Where(s => s.DemandaPercentil != null)
            .Select(s => s.GiroKey)
            .Distinct()
            .ToListAsync(cancellationToken);

        return Ok(keys);
    }

    // When each available giro's figures were computed. The OLDEST row wins: a resumed run keeps the
    // zones an earlier one already wrote, so the newest date would overstate how current the map is.
    [HttpGet("oportunidad/computed-dates")]
    public async Task<ActionResult<Dictionary<string, DateTime>>> GetOportunidadComputedDates(CancellationToken cancellationToken)
    {
        var dates = await _db.OportunidadScores
            .Where(s => s.DemandaPercentil != null)
            .GroupBy(s => s.GiroKey)
            .Select(g => new { g.Key, ComputedAt = g.Min(s => s.ComputedAt) })
            .ToListAsync(cancellationToken);

        return Ok(dates.ToDictionary(d => d.Key, d => d.ComputedAt));
    }

    // GET /api/geomarketing/oportunidad/settings — public (powers a live calculation every
    // visitor's request already goes through, same reasoning as BusinessTypeCriteriaController's
    // own GET: nothing here is secret). Admin-editable via the PUT below.
    [HttpGet("oportunidad/settings")]
    public async Task<ActionResult<OportunidadSettingsDto>> GetOportunidadSettings(CancellationToken cancellationToken)
    {
        var settings = await _oportunidadSettingsProvider.GetAsync(cancellationToken);
        return Ok(ToSettingsDto(settings));
    }

    // PUT /api/geomarketing/oportunidad/settings — admin-only, tunes Puntaje's vialidad weight and
    // the Huff model's distance decay/floor without a deploy, same operational pattern as
    // BusinessTypeCriteriaController's own PUT. Changes apply to every oportunidad request
    // immediately (cache invalidated below) — both the live per-viewport path and any FUTURE
    // recompute (a precomputed OportunidadScore row keeps whatever Huff knobs were live when it
    // was written; re-running the recompute is what picks up a new value for already-stored rows).
    [Authorize(Roles = "Admin")]
    [HttpPut("oportunidad/settings")]
    public async Task<ActionResult<OportunidadSettingsDto>> UpdateOportunidadSettings(OportunidadSettingsUpdateDto dto, CancellationToken cancellationToken)
    {
        if (dto.VialidadWeight is < 0 or > 1)
            return BadRequest(new { message = "VialidadWeight must be between 0 and 1." });
        if (dto.HuffDistanceDecayExponent <= 0)
            return BadRequest(new { message = "HuffDistanceDecayExponent must be greater than 0." });
        if (dto.HuffMinDistanceMeters <= 0)
            return BadRequest(new { message = "HuffMinDistanceMeters must be greater than 0." });

        var settings = await _db.OportunidadSettings.SingleAsync(cancellationToken);
        settings.VialidadWeight = dto.VialidadWeight;
        settings.HuffDistanceDecayExponent = dto.HuffDistanceDecayExponent;
        settings.HuffMinDistanceMeters = dto.HuffMinDistanceMeters;
        settings.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        _cache.Remove(OportunidadSettingsProvider.CacheKey);

        return Ok(ToSettingsDto(settings));
    }

    private static OportunidadSettingsDto ToSettingsDto(OportunidadSettings s) => new()
    {
        VialidadWeight = s.VialidadWeight,
        HuffDistanceDecayExponent = s.HuffDistanceDecayExponent,
        HuffMinDistanceMeters = s.HuffMinDistanceMeters,
        UpdatedAt = s.UpdatedAt
    };

    // Shared by ExportOportunidad and GetOportunidadProspeccion — both need "this AGEB's centroid
    // and which municipio it falls in" for a list of Cvegeos, not just one. Loads every
    // MunicipalBoundary once (a few hundred rows) and matches via Contains() in memory, cheaper
    // than one spatial query per AGEB (same bulk-prefilter-then-exact-check reasoning as every
    // other such pattern in this codebase). Default tuple (both null) for a Cvegeo with no
    // matching AgebPopulation row.
    private async Task<Dictionary<string, (Point? Centroid, string? Municipio)>> ResolveAgebLocationsAsync(List<string> cvegeos, CancellationToken cancellationToken)
    {
        var agebs = await _db.AgebPopulations.AsNoTracking()
            .Where(a => cvegeos.Contains(a.Cvegeo))
            .Select(a => new { a.Cvegeo, a.Boundary })
            .ToListAsync(cancellationToken);
        var municipalities = await _db.MunicipalBoundaries.AsNoTracking().ToListAsync(cancellationToken);

        return agebs.ToDictionary(a => a.Cvegeo, a =>
        {
            var centroid = a.Boundary.Centroid;
            var municipio = municipalities.FirstOrDefault(m => m.Boundary.Contains(centroid))?.Name;
            return ((Point?)centroid, municipio);
        });
    }

    private class OportunidadExportRow
    {
        [Name("cvegeo")] public string Cvegeo { get; set; } = string.Empty;
        [Name("municipio")] public string Municipio { get; set; } = string.Empty;
        [Name("lat")] public double Lat { get; set; }
        [Name("lng")] public double Lng { get; set; }
        [Name("puntaje")] public double? Puntaje { get; set; }
        [Name("confianza")] public double? Confianza { get; set; }
        [Name("demanda_percentil")] public double? DemandaPercentil { get; set; }
        [Name("vialidad_score")] public double? VialidadScore { get; set; }
        [Name("poblacion_vecindad")] public int? PoblacionVecindad { get; set; }
        [Name("oferta_vecindad")] public int? OfertaVecindad { get; set; }
        [Name("clientes_potenciales_huff")] public double? ClientesPotencialesHuff { get; set; }
    }

    // GET /api/geomarketing/oportunidad/export?giro=tiendas_3b — downloadable CSV of every
    // precomputed AGEB for this giro, ranked best Puntaje first — the same public, already-visible
    // map data a visitor can already click through one AGEB at a time, just as a spreadsheet for
    // offline review/prospecting. Public (same reasoning as available-giros/GetOportunidad: this
    // never exposes anything a visitor can't already see on the map). 404s (not an empty CSV) for
    // a giro the admin hasn't recomputed yet — matches available-giros' own "not ready" semantics.
    [HttpGet("oportunidad/export")]
    public async Task<IActionResult> ExportOportunidad([FromQuery] string giro, CancellationToken cancellationToken)
    {
        var scores = await _db.OportunidadScores.AsNoTracking()
            .Where(s => s.GiroKey == giro && s.DemandaPercentil != null)
            .ToListAsync(cancellationToken);
        if (scores.Count == 0)
            return NotFound(new { message = "No hay datos precalculados para este giro todavía." });

        var locations = await ResolveAgebLocationsAsync(scores.Select(s => s.Cvegeo).ToList(), cancellationToken);
        var settings = await _oportunidadSettingsProvider.GetAsync(cancellationToken);

        var rows = scores
            .Select(s =>
            {
                locations.TryGetValue(s.Cvegeo, out var loc);
                return new OportunidadExportRow
                {
                    Cvegeo = s.Cvegeo,
                    Municipio = loc.Municipio ?? string.Empty,
                    Lat = loc.Centroid?.Y ?? 0,
                    Lng = loc.Centroid?.X ?? 0,
                    Puntaje = OportunidadScoring.Blend(s.DemandaPercentil, s.VialidadScore, settings.VialidadWeight),
                    Confianza = OportunidadScoring.Confianza(s.PoblacionVecindad, s.NeighborCount, s.OfertaVecindad, s.VialidadScore),
                    DemandaPercentil = s.DemandaPercentil,
                    VialidadScore = s.VialidadScore,
                    PoblacionVecindad = s.PoblacionVecindad,
                    OfertaVecindad = s.OfertaVecindad,
                    ClientesPotencialesHuff = s.HuffCapturedDemand
                };
            })
            .OrderByDescending(r => r.Puntaje)
            .ToList();

        using var stream = new MemoryStream();
        await using (var writer = new StreamWriter(stream, leaveOpen: true))
        await using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture, leaveOpen: true))
        {
            await csv.WriteRecordsAsync(rows, cancellationToken);
        }

        return File(stream.ToArray(), "text/csv", $"oportunidad-{giro}.csv");
    }

    // GET /api/geomarketing/oportunidad/prospeccion?giro=tiendas_3b&municipio=Puebla&minPuntaje=70&page=1&pageSize=20
    // "Modo prospección" — the same precomputed data as ExportOportunidad (every AGEB with a
    // region-wide recompute for this giro), as an interactive, filterable, paginated list instead
    // of a CSV or a map you click through AGEB by AGEB. Public (same reasoning as every other
    // oportunidad/* endpoint: nothing here a visitor can't already see one click at a time) and
    // 404s for a giro the admin hasn't recomputed yet, same semantics as ExportOportunidad/
    // available-giros.
    [HttpGet("oportunidad/prospeccion")]
    public async Task<ActionResult<PagedResult<OportunidadProspeccionRowDto>>> GetOportunidadProspeccion(
        [FromQuery] string giro,
        [FromQuery] string? municipio,
        [FromQuery] double? minPuntaje,
        [FromQuery] int page,
        [FromQuery] int pageSize,
        CancellationToken cancellationToken)
    {
        var giroCriteria = await _db.BusinessTypeCriteria.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Key == giro, cancellationToken);
        if (giroCriteria is null)
            return BadRequest(new { message = "giro is not a supported business category for the opportunity map." });

        var scores = await _db.OportunidadScores.AsNoTracking()
            .Where(s => s.GiroKey == giro && s.DemandaPercentil != null)
            .ToListAsync(cancellationToken);
        if (scores.Count == 0)
            return NotFound(new { message = "No hay datos precalculados para este giro todavía." });

        var locations = await ResolveAgebLocationsAsync(scores.Select(s => s.Cvegeo).ToList(), cancellationToken);
        var settings = await _oportunidadSettingsProvider.GetAsync(cancellationToken);

        // Puntaje/Confianza/Explanation computed here, not stored — VialidadWeight is admin-tunable
        // live (OportunidadSettings), same reasoning as every other read of OportunidadScore.
        var rows = scores
            .Select(s =>
            {
                locations.TryGetValue(s.Cvegeo, out var loc);
                return new OportunidadProspeccionRowDto
                {
                    Cvegeo = s.Cvegeo,
                    Municipio = loc.Municipio ?? string.Empty,
                    Lat = loc.Centroid?.Y ?? 0,
                    Lng = loc.Centroid?.X ?? 0,
                    Puntaje = OportunidadScoring.Blend(s.DemandaPercentil, s.VialidadScore, settings.VialidadWeight),
                    Confianza = OportunidadScoring.Confianza(s.PoblacionVecindad, s.NeighborCount, s.OfertaVecindad, s.VialidadScore),
                    DemandaPercentil = s.DemandaPercentil,
                    VialidadScore = s.VialidadScore,
                    PoblacionVecindad = s.PoblacionVecindad,
                    OfertaVecindad = s.OfertaVecindad,
                    OfertaEnPoligono = s.OfertaEnPoligono,
                    SameBrandNearby = s.SameBrandNearby,
                    HuffCapturedDemand = s.HuffCapturedDemand,
                    Explanation = OportunidadScoring.Explanation(s.PoblacionVecindad, s.OfertaVecindad, s.OfertaEnPoligono, s.OfertaDataSource, s.HuffCapturedDemand, s.VialidadExplanation, regionWide: true, s.SameBrandNearby)
                };
            })
            .Where(r => string.IsNullOrWhiteSpace(municipio) || string.Equals(r.Municipio, municipio, StringComparison.OrdinalIgnoreCase))
            .Where(r => minPuntaje is null || (r.Puntaje is not null && r.Puntaje >= minPuntaje))
            .OrderByDescending(r => r.Puntaje)
            .ToList();

        // Same clamp/paginate shape as ListingsController.Search — filtered first (Puntaje is
        // computed in memory, not a column the DB can filter on), paginated after.
        var totalCount = rows.Count;
        var clampedPage = Math.Max(page, 1);
        var clampedPageSize = Math.Clamp(pageSize == 0 ? 20 : pageSize, 1, 100);
        var items = rows.Skip((clampedPage - 1) * clampedPageSize).Take(clampedPageSize).ToList();

        return Ok(new PagedResult<OportunidadProspeccionRowDto>
        {
            Items = items,
            Page = clampedPage,
            PageSize = clampedPageSize,
            TotalCount = totalCount
        });
    }

    // GET /api/geomarketing/oportunidad?giro=convenience_store&swLat=&swLng=&neLat=&neLng= —
    // "mapa de oportunidad" v1 (ver el plan aprobado): habitantes por tienda del giro en un radio
    // de 1 km alrededor de cada AGEB del viewport, con percentil calculado DENTRO del viewport
    // visible (no city-wide — ver OportunidadService). Mismo policy de rate-limit que
    // competitor-density/appreciation-potential: cada AGEB dispara una llamada DENUE real.
    [RejectExpiredToken]
    [HttpGet("oportunidad")]
    [EnableRateLimiting("geomarketing")]
    public async Task<ActionResult<List<OportunidadDto>>> GetOportunidad(
        [FromQuery] string giro,
        [FromQuery] double swLat,
        [FromQuery] double swLng,
        [FromQuery] double neLat,
        [FromQuery] double neLng,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(giro))
            return BadRequest(new { message = "giro is not a supported business category for the opportunity map." });
        if (!GeoValidation.IsValidLat(swLat)) return BadRequest(new { message = "swLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLat(neLat)) return BadRequest(new { message = "neLat must be a finite number between -90 and 90." });
        if (!GeoValidation.IsValidLng(swLng)) return BadRequest(new { message = "swLng must be a finite number between -180 and 180." });
        if (!GeoValidation.IsValidLng(neLng)) return BadRequest(new { message = "neLng must be a finite number between -180 and 180." });
        if (swLat >= neLat) return BadRequest(new { message = "swLat must be less than neLat." });
        if (swLng >= neLng) return BadRequest(new { message = "swLng must be less than neLng." });
        if (neLat - swLat > MaxAgebBoundsSpanDegrees || neLng - swLng > MaxAgebBoundsSpanDegrees)
            return BadRequest(new { message = $"Bounding box must not exceed {MaxAgebBoundsSpanDegrees} degrees in either dimension." });

        // This lookup IS the giro whitelist (same reasoning as AllowedSearchTerms above): the DENUE
        // search term that reaches IDenueService is giroCriteria.DenueSearchTerm, our own catalog's
        // value, never the caller's raw `giro` string — so every giro in business_type_criteria is
        // safe to expose here, not just the Fase 1 trio this endpoint originally launched with.
        var giroCriteria = await _db.BusinessTypeCriteria.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Key == giro, cancellationToken);
        if (giroCriteria is null)
            return BadRequest(new { message = "giro is not a supported business category for the opportunity map." });

        var bbox = GeoFactory.CreateBoundingBox(swLat, swLng, neLat, neLng);

        try
        {
            var settings = await _oportunidadSettingsProvider.GetAsync(cancellationToken);

            var agebs = await _db.AgebPopulations.AsNoTracking()
                .Where(a => a.Boundary.Intersects(bbox))
                .ToListAsync(cancellationToken);

            if (agebs.Count > MaxOportunidadAgebs)
                return BadRequest(new { message = $"Too many census zones in view ({agebs.Count}) — zoom in further to use the opportunity-map layer (max {MaxOportunidadAgebs})." });

            var cvegeosInView = agebs.Select(a => a.Cvegeo).ToList();
            var precomputed = await _db.OportunidadScores.AsNoTracking()
                .Where(s => s.GiroKey == giro && cvegeosInView.Contains(s.Cvegeo))
                .ToDictionaryAsync(s => s.Cvegeo, cancellationToken);

            // Only used when EVERY AGEB in view already has a region-wide row for this giro —
            // mixing a region-wide percentile for some AGEBs with a viewport-only one for others
            // in the same response would make Puntaje incomparable AGEB-to-AGEB, defeating the
            // point of ranking them against each other at all. Falls back to the live,
            // viewport-scoped calculation (OportunidadService, unchanged) for any giro/area the
            // admin hasn't recomputed yet via the endpoints below.
            var usePrecomputed = agebs.Count > 0 && agebs.All(a => precomputed.TryGetValue(a.Cvegeo, out var s) && s.DemandaPercentil is not null);

            List<OportunidadDto> result;
            if (usePrecomputed)
            {
                // A precomputed row's own VialidadScore can be stuck null forever otherwise — it
                // was frozen at whatever OverpassRoadNetworkService returned during that giro's one
                // region-wide recompute (admin-triggered, real $ cost per re-run, see this
                // endpoint's own comment) and nothing else ever retries it. Retrying live here is
                // free in the failure case (same Overpass call recompute would have made) and only
                // costs one more Overpass lookup per still-null AGEB in view (never DENUE/Places —
                // vialidad doesn't depend on giro) — nowhere near a full recompute's cost. A
                // success is persisted back (below) so every future view of this exact AGEB, in any
                // giro, is fixed for good; a repeat failure just leaves the row as it was.
                var refreshTasks = agebs.Select(async a =>
                {
                    var s = precomputed[a.Cvegeo];
                    if (s.VialidadScore is not null) return (Cvegeo: a.Cvegeo, VialidadScore: s.VialidadScore, VialidadExplanation: s.VialidadExplanation, Refreshed: false);
                    var centroid = a.Boundary.Centroid;
                    var (score, explanation) = await _oportunidadSignalCalculator.ComputeVialidadSignalAsync(a.Cvegeo, centroid.Y, centroid.X, cancellationToken);
                    return (Cvegeo: a.Cvegeo, VialidadScore: score, VialidadExplanation: explanation, Refreshed: score is not null);
                }).ToList();
                var refreshed = await Task.WhenAll(refreshTasks);
                var refreshByCvegeo = refreshed.ToDictionary(r => r.Cvegeo);

                result = agebs.Select(a =>
                {
                    var s = precomputed[a.Cvegeo];
                    var r = refreshByCvegeo[a.Cvegeo];
                    return new OportunidadDto
                    {
                        Cvegeo = a.Cvegeo,
                        Boundary = ToGeoJsonElement(a.Boundary),
                        Puntaje = OportunidadScoring.Blend(s.DemandaPercentil, r.VialidadScore, settings.VialidadWeight),
                        DemandaPercentil = s.DemandaPercentil,
                        Confianza = OportunidadScoring.Confianza(s.PoblacionVecindad, s.NeighborCount, s.OfertaVecindad, r.VialidadScore),
                        PoblacionVecindad = s.PoblacionVecindad,
                        OfertaVecindad = s.OfertaVecindad,
                        OfertaEnPoligono = s.OfertaEnPoligono,
                        SameBrandNearby = s.SameBrandNearby,
                        OfertaDataSource = s.OfertaDataSource,
                        HuffCapturedDemand = s.HuffCapturedDemand,
                        VialidadScore = r.VialidadScore,
                        Explanation = OportunidadScoring.Explanation(s.PoblacionVecindad, s.OfertaVecindad, s.OfertaEnPoligono, s.OfertaDataSource, s.HuffCapturedDemand, r.VialidadExplanation, regionWide: true, s.SameBrandNearby)
                    };
                }).ToList();

                var toPersist = refreshed.Where(r => r.Refreshed).ToList();
                if (toPersist.Count > 0)
                {
                    var cvegeosToPersist = toPersist.Select(r => r.Cvegeo).ToList();
                    var rowsToUpdate = await _db.OportunidadScores
                        .Where(sc => sc.GiroKey == giro && cvegeosToPersist.Contains(sc.Cvegeo))
                        .ToListAsync(cancellationToken);
                    foreach (var row in rowsToUpdate)
                    {
                        var r = refreshByCvegeo[row.Cvegeo];
                        row.VialidadScore = r.VialidadScore;
                        row.VialidadExplanation = r.VialidadExplanation;
                    }
                    await _db.SaveChangesAsync(cancellationToken);
                }
            }
            else
            {
                var scores = await _oportunidadService.AnalyzeAsync(agebs, giroCriteria, cancellationToken);
                result = agebs.Select((a, i) => new OportunidadDto
                {
                    Cvegeo = a.Cvegeo,
                    Boundary = ToGeoJsonElement(a.Boundary),
                    Puntaje = scores[i].Puntaje,
                    DemandaPercentil = scores[i].DemandaPercentil,
                    Confianza = scores[i].Confianza,
                    PoblacionVecindad = scores[i].PoblacionVecindad,
                    OfertaVecindad = scores[i].OfertaVecindad,
                    OfertaEnPoligono = scores[i].OfertaEnPoligono,
                    SameBrandNearby = scores[i].SameBrandNearby,
                    OfertaDataSource = scores[i].OfertaDataSource,
                    HuffCapturedDemand = scores[i].HuffCapturedDemand,
                    VialidadScore = scores[i].VialidadScore,
                    Explanation = scores[i].Explanation
                }).ToList();
            }

            return Ok(result);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            _logger.LogError(ex, "Failed to compute oportunidad in bounds {SwLat},{SwLng} - {NeLat},{NeLng}", swLat, swLng, neLat, neLng);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load opportunity data right now." });
        }
    }

    // POST /api/geomarketing/oportunidad/recompute?giro=convenience_store — admin-only, recomputes
    // DemandaPercentil/VialidadScore region-wide (every AgebPopulation, not just one viewport) for
    // one giro, or every giro in BusinessTypeCriteria when giro is omitted. Not a scheduled job: a
    // full run makes one DENUE call per AGEB per giro plus one Overpass call per AGEB — thousands
    // of calls against free, rate-limited external APIs — so it's triggered by an admin
    // deliberately, same operational pattern as ListingsController's own
    // BackfillViabilityMatches, not something that should run unattended on a timer yet. Fires in
    // the background via its own DI scope (not this request's _db, which is disposed the moment
    // this action returns) and returns immediately — same reasoning as BackfillViabilityMatches.
    [Authorize(Roles = "Admin")]
    [HttpPost("oportunidad/recompute")]
    public async Task<IActionResult> RecomputeOportunidad(
        [FromQuery] string? giro,
        [FromServices] IOptions<GoogleMapsOptions> googleMaps,
        [FromQuery] bool confirm = false,
        CancellationToken cancellationToken = default)
    {
        if (!confirm)
        {
            // The recompute never asks Google; the estimate only says how much work it is.
            var agebs = await _db.AgebPopulations.CountAsync(cancellationToken);
            var paidGiros = await _db.BusinessTypeCriteria.CountAsync(
                g => (giro == null || g.Key == giro) && g.UsesGooglePlaces && g.CompetitorExclusionRadiusMeters != null,
                cancellationToken);
            return Conflict(RecomputeEstimate.For(agebs * paidGiros, 0, googleMaps.Value.PlacesApiEnabled, "combinaciones de zona y giro"));
        }

        _ = Task.Run(async () =>
        {
            using var scope = _scopeFactory.CreateScope();
            var recomputeService = scope.ServiceProvider.GetRequiredService<IOportunidadRecomputeService>();
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<GeomarketingController>>();
            try
            {
                await recomputeService.RecomputeAsync(giro, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Oportunidad recompute failed for giro {Giro}", giro);
            }
        });

        return Accepted(new { message = "Recompute started in the background — check the logs for completion, or poll oportunidad/recompute-status.", giro });
    }

    // GET /api/geomarketing/oportunidad/recompute-status — last-computed timestamp and AGEB count
    // per giro, read straight from OportunidadScore instead of a separate in-memory tracker that
    // could drift from what's actually in the table. A giro missing from this list has never been
    // recomputed, which GetOportunidad already treats the same as "not precomputed yet" by
    // falling back to the live per-viewport calculation.
    [Authorize(Roles = "Admin")]
    [HttpGet("oportunidad/recompute-status")]
    public async Task<ActionResult<List<OportunidadRecomputeStatusDto>>> GetOportunidadRecomputeStatus(CancellationToken cancellationToken)
    {
        var scoreStatus = await _db.OportunidadScores
            .GroupBy(s => s.GiroKey)
            .Select(g => new { GiroKey = g.Key, AgebCount = g.Count(), LastComputedAt = g.Max(s => s.ComputedAt) })
            .ToListAsync(cancellationToken);

        // OportunidadRecomputeRun (added alongside the batched/resumable recompute, 2026-12-08) —
        // a giro here has an in-progress or interrupted run even if it has zero OportunidadScore
        // rows yet (e.g. a fresh run whose first batch hasn't persisted), so this is merged with
        // scoreStatus above by GiroKey rather than joined onto it.
        var runs = await _db.OportunidadRecomputeRuns.ToDictionaryAsync(r => r.GiroKey, cancellationToken);

        // Rows belonging to each giro's CURRENT run specifically — scoreStatus's own AgebCount can
        // include stale rows an earlier, now-superseded run left behind while a resume is still
        // catching up to them, which would overstate progress if used directly.
        var doneInCurrentRunByGiro = await _db.OportunidadScores
            .Where(s => s.RecomputeRunId != null)
            .GroupBy(s => new { s.GiroKey, s.RecomputeRunId })
            .Select(g => new { g.Key.GiroKey, g.Key.RecomputeRunId, Count = g.Count() })
            .ToDictionaryAsync(g => (g.GiroKey, g.RecomputeRunId!.Value), g => g.Count, cancellationToken);

        var giroKeys = scoreStatus.Select(s => s.GiroKey).Union(runs.Keys);
        var status = giroKeys.Select(key =>
        {
            var score = scoreStatus.FirstOrDefault(s => s.GiroKey == key);
            var hasRun = runs.TryGetValue(key, out var run);
            return new OportunidadRecomputeStatusDto
            {
                GiroKey = key,
                AgebCount = score?.AgebCount ?? 0,
                LastComputedAt = score?.LastComputedAt ?? default,
                RunInProgress = hasRun && run!.FinishedAt is null,
                AgebsDone = hasRun ? doneInCurrentRunByGiro.GetValueOrDefault((key, run!.RunId)) : null,
                AgebsTotal = hasRun ? run!.TotalAgebs : null,
                RunStartedAt = hasRun ? run!.StartedAt : null
            };
        }).ToList();

        return Ok(status);
    }
}
