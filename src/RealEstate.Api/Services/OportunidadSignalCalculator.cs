using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

// PoblacionVecindad/OfertaVecindad/HuffCapturedDemand all come out of the same neighbor-AGEB +
// DENUE-competitor lookup (see ComputeDemandSignalAsync), so they're returned together instead of
// through three separate calls that would each redo the same DB/DENUE round trip. OfertaDataSource
// is "google_places" when DENUE found nothing and the Places fallback is what actually answered
// (see FetchCompetitorsAsync's own comment) — null when DENUE itself answered (even with a real
// 0) or when both sources failed/found nothing, same "null means unflagged, not a black box"
// reasoning as BusinessViabilityDto.CompetitorsDataSource.
public record DemandSignal(int? PoblacionVecindad, int NeighborCount, int? OfertaVecindad, int? OfertaEnPoligono, string? OfertaDataSource, double? HuffCapturedDemand, int? SameBrandNearby);

public interface IOportunidadSignalCalculator
{
    Task<DemandSignal> ComputeDemandSignalAsync(string cvegeo, double lat, double lng, BusinessTypeCriteria giro, CancellationToken cancellationToken = default);
    Task<(double? Score, string? Explanation)> ComputeVialidadSignalAsync(string cvegeo, double lat, double lng, CancellationToken cancellationToken = default);
}

// Per-AGEB raw signal lookups (demanda/oferta/Huff, vialidad/acceso OSM) shared by
// OportunidadService (live, per-viewport) and OportunidadRecomputeService (region-wide precompute)
// — extracted out of OportunidadService (which originally owned these as private methods) so both
// callers pay for exactly one implementation of "ask DENUE/Overpass about this point", not two
// copies that could drift.
public class OportunidadSignalCalculator : IOportunidadSignalCalculator
{
    // Same "a few city blocks" neighborhood radius AppreciationPotentialService.NeighborAgebRadiusMeters
    // documents, but wider — a shopper's walk/drive to the nearest convenience-format store
    // reaches further than "is this AGEB about to converge with its immediate neighbor". Also
    // reused as the vialidad/acceso signal's own search radius below — "is this AGEB well
    // connected" is asked over the same neighborhood the demand/oferta signals already cover.
    public const double NeighborhoodRadiusMeters = 1000;

    // Same timeout AppreciationPotentialService.ConnectivitySignalTimeout uses, same reasoning:
    // Overpass's free mirrors are occasionally all slow or down at once. Raised from 8s to 15s
    // 2026-12-13: confirmed live in prod logs that every /mapa "Vialidad" lookup was coming back
    // "no disponible" because overpass-api.de and overpass.kumi.systems (the first two of three
    // mirrors OverpassRoadNetworkService.FetchAsync hedges across) were BOTH returning their own
    // HTML error pages with a 200 status instead of real JSON — the exact failure mode that
    // class's own FetchAsync comment already documents for kumi.systems alone, now hitting two
    // mirrors at once. Each failing fast still costs the 2s HedgeDelay before the third (working)
    // mirror even launches, and this call awaits TWO such hedge chases concurrently (roads AND
    // transit) — 8s wasn't enough slack for the only-healthy mirror to answer before this
    // CancelAfter fired and threw away an otherwise-successful result.
    private static readonly TimeSpan ConnectivitySignalTimeout = TimeSpan.FromSeconds(15);

    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly IDenueService _denueService;
    private readonly IGooglePlacesService _placesService;
    private readonly IRoadNetworkService _roadNetworkService;
    private readonly IOportunidadSettingsProvider _settingsProvider;
    private readonly ILogger<OportunidadSignalCalculator> _logger;

    public OportunidadSignalCalculator(
        IDbContextFactory<ApplicationDbContext> dbContextFactory,
        IDenueService denueService,
        IGooglePlacesService placesService,
        IRoadNetworkService roadNetworkService,
        IOportunidadSettingsProvider settingsProvider,
        ILogger<OportunidadSignalCalculator> logger)
    {
        _dbContextFactory = dbContextFactory;
        _denueService = denueService;
        _placesService = placesService;
        _roadNetworkService = roadNetworkService;
        _settingsProvider = settingsProvider;
        _logger = logger;
    }

    public async Task<DemandSignal> ComputeDemandSignalAsync(string cvegeo, double lat, double lng, BusinessTypeCriteria giro, CancellationToken cancellationToken = default)
    {
        var neighborsTask = FetchNeighborsAsync(cvegeo, lat, lng, cancellationToken);
        var competitorsTask = FetchCompetitorsAsync(cvegeo, giro, lat, lng, cancellationToken);
        var settingsTask = _settingsProvider.GetAsync(cancellationToken);
        await Task.WhenAll(neighborsTask, competitorsTask, settingsTask);

        var neighbors = neighborsTask.Result;
        var (competitors, ofertaDataSource) = competitorsTask.Result;
        var settings = settingsTask.Result;

        int? poblacionVecindad = neighbors is null ? null : neighbors.Sum(n => n.Population);
        int neighborCount = neighbors?.Count ?? 0;

        // OfertaVecindad stays radius-based (the giro's competitor radius around the centroid) — the
        // number that actually feeds Huff/Confianza below, because a real shopper doesn't care
        // whether a store sits on the other side of an AGEB's census boundary. OfertaEnPoligono is
        // a SEPARATE, purely informational count: how many of those same competitors fall inside
        // the real "vecindad" shape (the union of every neighbor AGEB's own polygon) rather than
        // just within the circle — surfaced so a property right at a polygon's edge can show both
        // "0 within this exact zone" and "3 within the broader radius" instead of just one number
        // that hides the other. Never used to drive the Huff/Confianza math itself.
        int? ofertaVecindad = competitors?.Count;
        int? ofertaEnPoligono = neighbors is not null && competitors is { } realCompetitors
            ? FilterToNeighborhoodShape(realCompetitors, neighbors).Count
            : null;

        // How many of OfertaVecindad's own competitors are actually THIS giro's own chain (see
        // BusinessTypeCriteria.OwnBrandNames) rather than true competition — null when the giro
        // isn't tied to one specific brand (most of the catalog) or the competitor fetch itself
        // failed, same nullability as OfertaVecindad. Never subtracted from OfertaVecindad/Huff —
        // purely informational, so "cannibalization" can be flagged without silently changing what
        // every existing caller already reads as "nearby competition."
        int? sameBrandNearby = string.IsNullOrWhiteSpace(giro.OwnBrandNames) || competitors is null
            ? null
            : CountSameBrand(competitors, giro.OwnBrandNames);

        // Huff needs a population to distribute (neighbors) but, like Puntaje's own ?? 0 fallback
        // below, treats a failed DENUE lookup as "no known competition" rather than invalidating
        // the whole estimate — same simplification the pre-Huff habPorTienda ratio already made.
        // giro's own exponent (set for a handful of giros whose distance sensitivity clearly
        // diverges from the shared default — see BusinessTypeCriteria.HuffDistanceDecayExponentOverride)
        // wins over the shared, giro-agnostic settings value.
        double distanceDecayExponent = giro.HuffDistanceDecayExponentOverride ?? settings.HuffDistanceDecayExponent;
        double? huffCapturedDemand = neighbors is null
            ? null
            : ComputeHuffCapturedDemand(neighbors, competitors ?? new List<DenueEstablishment>(), distanceDecayExponent, settings.HuffMinDistanceMeters);

        return new DemandSignal(poblacionVecindad, neighborCount, ofertaVecindad, ofertaEnPoligono, ofertaDataSource, huffCapturedDemand, sameBrandNearby);
    }

    private async Task<List<NearbyAgeb>?> FetchNeighborsAsync(string cvegeo, double lat, double lng, CancellationToken cancellationToken)
    {
        try
        {
            // One short-lived context per call (IDbContextFactory) — callers run this concurrently
            // with the DENUE/vialidad lookups, and a single DbContext instance can't serve
            // concurrent operations even within one AGEB's own computation.
            // excludeCvegeo: null — this is "population within radius of this point", so the
            // AGEB's own population (distance 0 to its own centroid) should count, unlike
            // AppreciationPotentialService's self-excluding convergence signal.
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            return await AgebNeighborhood.FindNearbyAsync(db, lat, lng, NeighborhoodRadiusMeters, excludeCvegeo: null, cancellationToken);
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: neighborhood population lookup failed for AGEB {Cvegeo}", cvegeo);
            return null;
        }
    }

    private async Task<(List<DenueEstablishment>? Competitors, string? DataSource)> FetchCompetitorsAsync(string cvegeo, BusinessTypeCriteria giro, double lat, double lng, CancellationToken cancellationToken)
    {
        // Same radius as every other competitor count for this giro (the catalog's). A giro
        // without one has no competition to evaluate anywhere.
        if (giro.CompetitorExclusionRadiusMeters is not { } radiusMeters) return (null, null);

        List<DenueEstablishment>? establishments;
        try
        {
            // ListNearbyAsync, not CountNearbyAsync — the Huff split needs each competitor's own
            // coordinates, not just how many there are. Same cache entry either way (CountNearbyAsync
            // is implemented as this call's .Count), so this isn't a second DENUE round trip.
            establishments = await _denueService.ListChainAsync(giro.DenueSearchTerm, lat, lng, radiusMeters, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: DENUE oferta lookup failed for AGEB {Cvegeo}, giro {Giro}", cvegeo, giro.Key);
            return (null, null);
        }

        // DENUE's census lags real openings — confirmed live, 2026-12-07, a Tiendas 3B that
        // genuinely exists (and shows on Google Maps) wasn't registered in DENUE at all for this
        // AGEB. Same fallback ViabilityAnalysisService.ScoreBusinessAsync's own "Competencia
        // directa" check already uses, same reasoning: only tried when DENUE found literally
        // nothing, so this never doubles the call (and its cost) for the common case where DENUE
        // already answered, and never risks duplicate/mismatched entries from merging two sources.
        if (establishments.Count == 0 && giro.UsesGooglePlaces)
        {
            try
            {
                var placesResults = ChainNameFilter.Apply(giro.DenueSearchTerm, await _placesService.SearchNearbyAsync(giro.DenueSearchTerm, lat, lng, radiusMeters, cancellationToken));
                if (placesResults.Count > 0) return (placesResults, "google_places");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Oportunidad: Google Places oferta fallback failed for AGEB {Cvegeo}, giro {Giro}", cvegeo, giro.Key);
            }
        }

        return (establishments, null);
    }

    // The real neighborhood shape — union of every neighbor AGEB's own polygon (see NearbyAgeb's
    // own comment for why) — a competitor's point must fall inside this, not just within
    // NeighborhoodRadiusMeters of the centroid, to count: a circle can include a point
    // administratively outside the zone (across a highway, in an unrelated colonia on the other
    // side of a boundary) that a radius alone can't tell apart from one genuinely inside.
    private static List<DenueEstablishment> FilterToNeighborhoodShape(List<DenueEstablishment> establishments, List<NearbyAgeb> neighbors)
    {
        if (establishments.Count == 0 || neighbors.Count == 0) return establishments;

        Geometry neighborhoodShape = neighbors[0].Boundary;
        for (var i = 1; i < neighbors.Count; i++)
        {
            neighborhoodShape = neighborhoodShape.Union(neighbors[i].Boundary);
        }

        // Covers, not Contains — a competitor address sitting exactly on the line shared by two
        // neighbor AGEBs (common: many addresses sit along the very street that is the census
        // boundary) is still genuinely inside the neighborhood, and Contains alone excludes
        // boundary points.
        return establishments
            .Where(e => neighborhoodShape.Covers(GeoFactory.Instance.CreatePoint(new Coordinate(e.Lng, e.Lat))))
            .ToList();
    }

    // Case-insensitive WHOLE-WORD match, not a bare substring — DENUE/Places names carry legal
    // suffixes and branch qualifiers ("OXXO GAS", "TIENDAS 3B SA DE CV"), so a single brand
    // fragment per OwnBrandNames token (comma-separated, same parsing convention as
    // AnchorCategoryKeys — see ViabilityAnalysisService's own anchor-matching code) is what
    // actually needs to match. Word boundaries matter here specifically: a bare substring match on
    // "BARA" (giro id 27's own brand fragment) would also match "ROPA BARATA"/"TODO BARATO" — very
    // common unrelated Mexican retail signage — inflating the cannibalization count with false
    // positives (found in review 2026-12-08). Apostrophes are stripped from both sides before
    // matching ("DOMINO'S PIZZA" vs. DENUE/Places possibly normalizing to "DOMINOS PIZZA" with no
    // apostrophe at all) — found in the same review — so a brand fragment with a possessive 's
    // doesn't silently miss the one spelling DENUE/Places actually used.
    private static int CountSameBrand(List<DenueEstablishment> competitors, string ownBrandNames)
    {
        var brandMatchers = ownBrandNames
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(BrandMatcher)
            .ToList();
        return competitors.Count(c => brandMatchers.Any(matches => matches(StripApostrophes(c.Name))));
    }

    private static Func<string, bool> BrandMatcher(string brand)
    {
        // "3B" is also written "TRES B", which no word match on the brand itself would find.
        if (brand.Equals("3B", StringComparison.OrdinalIgnoreCase))
            return ChainNameFilter.IsTiendas3BStore;
        var pattern = new Regex($@"\b{Regex.Escape(StripApostrophes(brand))}\b", RegexOptions.IgnoreCase);
        return pattern.IsMatch;
    }

    private static string StripApostrophes(string value) => value.Replace("'", "").Replace("’", "");

    // Huff (1964) gravity model, simplified to equal "attractiveness" for every store (this app has
    // no reliable store-size/sales data per DENUE establishment to weight by, so every store —
    // the hypothetical new one and every real competitor — pulls demand purely by distance).
    // For each nearby AGEB (treated as a population point at its own centroid), splits its
    // population between the candidate site and every real competitor in proportion to
    // 1/distance^distanceDecayExponent, then sums the share the candidate site would capture
    // across every population point — a single number of "people" instead of a raw competitor
    // count, because it accounts for HOW CLOSE each competitor actually is, not just whether one
    // exists somewhere in the same 1,000 m radius. distanceDecayExponent/minDistanceMeters come
    // from OportunidadSettings (admin-editable), not a fixed constant — see its own comment.
    private static double ComputeHuffCapturedDemand(List<NearbyAgeb> neighbors, List<DenueEstablishment> competitors, double distanceDecayExponent, double minDistanceMeters)
    {
        double captured = 0;

        foreach (var neighbor in neighbors)
        {
            var newSiteAttraction = 1.0 / Math.Pow(Math.Max(neighbor.DistanceMeters, minDistanceMeters), distanceDecayExponent);
            var totalAttraction = newSiteAttraction;

            foreach (var competitor in competitors)
            {
                var distance = Math.Max(GeoFactory.DistanceMeters(neighbor.Lat, neighbor.Lng, competitor.Lat, competitor.Lng), minDistanceMeters);
                totalAttraction += 1.0 / Math.Pow(distance, distanceDecayExponent);
            }

            var probabilityChoosesNewSite = newSiteAttraction / totalAttraction;
            captured += neighbor.Population * probabilityChoosesNewSite;
        }

        return Math.Round(captured, 1);
    }

    // Weighted into Puntaje per OportunidadSettings.VialidadWeight (admin-editable): real vialidad
    // principal/transporte público nearby, not DENUE or Google — same OSM/Overpass source and
    // same 100/50/0 scoring AppreciationPotentialService.AddConnectivitySignalAsync already uses
    // for its own conectividad signal, so "well connected" means the same thing in both features.
    public async Task<(double? Score, string? Explanation)> ComputeVialidadSignalAsync(string cvegeo, double lat, double lng, CancellationToken cancellationToken = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ConnectivitySignalTimeout);

        try
        {
            var roadsTask = _roadNetworkService.FindMajorRoadsNearbyAsync(lat, lng, (int)NeighborhoodRadiusMeters, timeoutCts.Token);
            var transitTask = _roadNetworkService.FindTransitNearbyAsync(lat, lng, (int)NeighborhoodRadiusMeters, timeoutCts.Token);
            await Task.WhenAll(roadsTask, transitTask);

            var hasRoad = roadsTask.Result.Count > 0;
            var hasTransit = transitTask.Result.Count > 0;
            double score = (hasRoad, hasTransit) switch
            {
                (true, true) => 100,
                (true, false) or (false, true) => 50,
                _ => 0
            };
            var explanation = (hasRoad, hasTransit) switch
            {
                (true, true) => "Vialidad principal y transporte público cerca.",
                (true, false) => "Vialidad principal cerca, sin transporte público cercano.",
                (false, true) => "Transporte público cerca, sin vialidad principal cercana.",
                _ => "Sin vialidad principal ni transporte público cercano."
            };
            return (score, explanation);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: vialidad signal unavailable or timed out for AGEB {Cvegeo}", cvegeo);
            return (null, null);
        }
    }
}
