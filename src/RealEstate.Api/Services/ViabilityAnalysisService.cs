using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

// Everything about the lot itself (not the surrounding area — population/competition come from
// DENUE/census lookups instead) that feeds the viability checks. All optional: this is reusable
// from a bare map click later (no listing attached yet), not just an existing Land listing.
public record ViabilityLotContext(
    double? FrontageMeters,
    double? LotSizeSqm,
    bool? IsCornerLot,
    bool? HasPavedStreet,
    bool? HasVehicleAccess,
    string? LandUseCategoryName,
    bool? HasPotableWater,
    bool? HasDrainage,
    bool? HasElectricity,
    TopographyType? Topography,
    bool? IsFloodRiskZone,
    bool? IsFreeOfLiens,
    bool? HasPropertyTaxDebt,
    bool? HasWaterDebt,
    VialidadType? PrimaryVialidadType,
    // CUS (coeficiente de utilización de suelo) — only read by density-sensitive criteria (see
    // BusinessTypeCriteria.MinCusRatio), e.g. an apartment building's buildable area is LotSizeSqm
    // × CusCoefficient, not just whether the raw lot is big enough.
    double? CusCoefficient,
    // How many streets the lot fronts on — a corner lot is the common case (2), but a through-lot
    // spanning a whole block can front on more. Used for the "Frentes múltiples" bonus check.
    int? StreetFrontageCount,
    // Zoning-allowed maximum building height for this lot's land-use category — the closest real
    // signal to "can a building this tall go here" we have (there's no as-built structure-height
    // field on Listing). Used against BusinessTypeCriteria.MinBuildingHeightMeters.
    double? MaxHeightMeters,
    int? ParkingSpaces,
    LotShapeType? LotShape,
    // Where the lot actually meets the street (its vehicle entrance), when captured separately
    // from the point this analysis is centered on — see Listing.AccessPointLatitude's own
    // comment. Null falls back to the analysis's own lat/lng, same as every other optional field
    // here; only the route-connectivity check below reads this (population/competition/etc. all
    // stay centered on the listing's main point).
    double? AccessPointLatitude = null,
    double? AccessPointLongitude = null,
    // What whoever published the lot says about its street; null lets OpenStreetMap decide.
    bool? IsDeadEndStreet = null)
{
    // Which giros this analysis may ask Google about; see PlacesScope.
    public PlacesScope Places { get; init; } = PlacesScope.None;
}

// Google is only asked when someone picks a giro to verify, and then about that one only: no page
// load, report or background recompute spends Places calls on its own.
public sealed record PlacesScope(string? GiroKey)
{
    public static readonly PlacesScope None = new((string?)null);
    public static PlacesScope Only(string giroKey) => new(giroKey);
    public bool Includes(string giroKey) => GiroKey == giroKey;
}


public interface IViabilityAnalysisService
{
    // Scores every BusinessTypeCriteria row against one point/lot, explaining each check — the
    // data behind the "Reporte de Viabilidad Comercial" lead magnet (see ListingsController's
    // viability-report endpoint) and the listing-detail preview section.
    Task<ViabilityAnalysisDto> AnalyzeAsync(double lat, double lng, ViabilityLotContext lot, CancellationToken cancellationToken = default);
}

public class ViabilityAnalysisService : IViabilityAnalysisService
{
    // A flood zone or unresolved debt/lien is a real-money, real-risk problem for ANY business
    // type, not just a point against one of many equally-weighted checks — capping the score
    // keeps a property with one serious blocker from still reading as "90% viable" just because
    // its lot dimensions happen to be generous.
    // Hard cap on Places (New) fallback calls per single AnalyzeAsync run — the real cost
    // multiplier isn't missing caching, it's fan-out: every criterion in the catalog gets scored
    // on every lot analysis, and each one can trigger up to 2 Places calls (competitor + synergy,
    // both below) whenever DENUE has a gap for that giro at that spot. In a poorly DENUE-covered
    // area a handful of lot analyses can silently turn into dozens of billed calls. Once the
    // budget is spent, remaining criteria just skip the Places fallback for the rest of this
    // analysis (DENUE's own answer, usually "nothing found", still stands) rather than disabling
    // it mid-catalog in an order-dependent way that's hard to reason about.
    // Competitors of the priority giros spend it first, then the other chains' competitors, then
    // synergies and the remaining giros (ChainTerrainRules.BudgetOrder).
    public const int MaxPlacesCallsPerAnalysis = 10;

    private const int HardBlockerScoreCap = 45;

    // User-specified (2026-12-15): must land clearly below the 15% "No viable" threshold, for
    // RequiresPavedStreetAccess — see that field's own comment for why this is stricter than the
    // general HardBlockerScoreCap above.
    private const int SevereHardBlockerScoreCap = 10;

    // Ley de Aguas Nacionales, Art. 3 fracción VIII: la ribera/zona federal es una faja de 10 m
    // contigua al cauce (de propiedad nacional, no edificable/no titulable), que baja a 5 m solo en
    // cauces con anchura no mayor de 5 m. No tenemos el ancho del cauce en los datos importados
    // (OSM no lo trae), así que usamos 10 m para todos los casos — esto puede sobre-marcar algún
    // arroyo angosto como bloqueado cuando legalmente bastaría con 5 m, pero nunca al revés, que es
    // el error que de verdad importa para un predio que se va a vender. Es un bloqueador LEGAL (no
    // se puede titular/edificar esa franja), no una afirmación de riesgo de inundación — eso
    // necesitaría datos reales de la mancha de inundación (Atlas de Riesgo CONAGUA/CENAPRED), que
    // no tenemos.
    private const double WaterZonaFederalMeters = 10;

    private readonly ApplicationDbContext _db;
    private readonly IDenueService _denueService;
    private readonly IGooglePlacesService _placesService;
    private readonly IPoiProximityService _poiProximityService;
    private readonly IPopulationDensityService _populationDensityService;
    private readonly IRoadNetworkService _roadNetworkService;
    private readonly IGoogleTrafficService _googleTrafficService;
    private readonly IOportunidadSettingsProvider _oportunidadSettingsProvider;
    private readonly IErrorLogService _errorLogService;
    private readonly IPersistentCacheService _persistentCache;
    private readonly ILogger<ViabilityAnalysisService> _logger;

    public ViabilityAnalysisService(
        ApplicationDbContext db,
        IDenueService denueService,
        IGooglePlacesService placesService,
        IPoiProximityService poiProximityService,
        IPopulationDensityService populationDensityService,
        IRoadNetworkService roadNetworkService,
        IGoogleTrafficService googleTrafficService,
        IOportunidadSettingsProvider oportunidadSettingsProvider,
        IErrorLogService errorLogService,
        IPersistentCacheService persistentCache,
        ILogger<ViabilityAnalysisService> logger)
    {
        _persistentCache = persistentCache;
        _db = db;
        _denueService = denueService;
        _placesService = placesService;
        _poiProximityService = poiProximityService;
        _populationDensityService = populationDensityService;
        _roadNetworkService = roadNetworkService;
        _googleTrafficService = googleTrafficService;
        _oportunidadSettingsProvider = oportunidadSettingsProvider;
        _errorLogService = errorLogService;
        _logger = logger;
    }

    // Best-effort: a failure writing to ErrorLog must never mask or compound the original
    // lookup failure. CancellationToken.None, not the request's own token — the lookup we're
    // logging about often failed WITH a TaskCanceledException (an HttpClient timeout), and this
    // write must still land even then (same reasoning as GlobalExceptionMiddleware's own catch).
    private async Task LogDataSourceFailureAsync(string section, Exception ex)
    {
        try
        {
            await _errorLogService.LogAsync(ErrorSource.Backend, ErrorSeverity.Warning, section, ex.Message, ex.ToString(), null, null, null, CancellationToken.None);
        }
        catch (Exception logEx)
        {
            _logger.LogWarning(logEx, "Failed to write ErrorLog for a {Section} data-source failure", section);
        }
    }

    // Null = unknown (Overpass failed, or no mapped street near enough), never assumed open.
    private async Task<bool?> DetectDeadEndAsync(double lat, double lng, CancellationToken cancellationToken)
    {
        try
        {
            var key = FormattableString.Invariant($"street-access:{lat:F5}:{lng:F5}");
            var result = await _persistentCache.GetOrCreateAsync(key, TimeSpan.FromDays(30), async () =>
                new StreetAccessResult(StreetAccess.IsDeadEnd(
                    await _roadNetworkService.FindStreetsNearbyAsync(lat, lng, StreetAccess.ExitRadiusMeters, cancellationToken), lat, lng)),
                cancellationToken);
            return result.IsDeadEnd;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Street-access lookup failed during viability analysis at {Lat},{Lng}", lat, lng);
            return null;
        }
    }

    // Population within the radius, plus the share of it that's realistically reachable: people
    // across a mapped river/canal/railway (see CatchmentBarrier) are discounted, but only within
    // the first kilometer, where they'd walk. Farther out they drive and cross wherever there's a
    // bridge, which the cut geometry knows nothing about.
    private async Task<(PopulationDensityDto? Population, double Fraction)> LoadPopulationAsync(double lat, double lng, int radiusMeters, CancellationToken cancellationToken)
    {
        PopulationDensityDto? population = null;
        var fraction = 1.0;
        try
        {
            population = await _populationDensityService.GetAsync(lat, lng, radiusMeters, cancellationToken);
            if (population is not null)
            {
                var walkMeters = Math.Min(radiusMeters, PopulationDensityService.DefaultRadiusMeters);
                var walkFraction = await CatchmentBarrier.ReachableFractionAsync(_db, PopulationDensityService.Circle(lat, lng, walkMeters), lat, lng, cancellationToken);
                var walkPopulation = walkMeters == radiusMeters
                    ? population
                    : await _populationDensityService.GetAsync(lat, lng, walkMeters, cancellationToken);
                fraction = ReachableShare(population.Population, walkPopulation?.Population ?? 0, walkFraction);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Population lookup failed during viability analysis at {Lat},{Lng}", lat, lng);
        }
        return (population, fraction);
    }

    // Only the walkable population is discounted; everyone farther out still counts.
    public static double ReachableShare(int population, int walkPopulation, double walkFraction) =>
        population <= 0 ? 1.0 : 1.0 - walkPopulation * (1.0 - walkFraction) / population;

    private static int? Reachable(PopulationDensityDto? population, double fraction) =>
        population is null ? null : (int)Math.Round(population.Population * fraction);

    public async Task<ViabilityAnalysisDto> AnalyzeAsync(double lat, double lng, ViabilityLotContext lot, CancellationToken cancellationToken = default)
    {
        var criteria = await _db.BusinessTypeCriteria.AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
        var synergyRules = await _db.BusinessSynergyRules.AsNoTracking().ToListAsync(cancellationToken);

        // The headline figure (and the fallback for a giro with no radius of its own). Only urban
        // AGEBs are imported (see database/data-imports/ageb-boundaries/README.md), so a lot with
        // none in range has PopulationDataAvailable false rather than being treated as a failure.
        var (population, catchmentBarrierFraction) = await LoadPopulationAsync(lat, lng, PopulationDensityService.DefaultRadiusMeters, cancellationToken);
        var effectivePopulation = Reachable(population, catchmentBarrierFraction);

        // Started with the other external lookups, not after them: a slow Overpass would otherwise add
        // its whole wait to the request. Safe alongside them, it never touches _db. The vehicle
        // entrance, when captured, says which street the lot really faces.
        var deadEndTask = lot.IsDeadEndStreet is null && criteria.Any(c => c.RequiresThroughTraffic)
            ? DetectDeadEndAsync(lot.AccessPointLatitude ?? lat, lot.AccessPointLongitude ?? lng, cancellationToken)
            : Task.FromResult(lot.IsDeadEndStreet);
        var poiProximityTask = _poiProximityService.AnalizarAsync(lat, lng, cancellationToken);
        var transitTask = FindTransitGeneratorsAsync(lat, lng, cancellationToken);
        var nearbyRoadsTask = FindNearbyRoadsAsync(lat, lng, cancellationToken);
        var nearbyFraccionamientosTask = FindNearbyFraccionamientosAsync(lat, lng, cancellationToken);
        await Task.WhenAll(poiProximityTask, transitTask, nearbyRoadsTask, nearbyFraccionamientosTask);
        var nearbyFraccionamientos = nearbyFraccionamientosTask.Result;

        // Not run inside the Task.WhenAll above: FindNearbyFraccionamientosAsync already uses
        // this same _db instance concurrently with it there would throw ("a second operation was
        // started on this context instance before a previous operation completed") — DbContext
        // isn't thread-safe. Sequential here, after the other _db-using task has finished, is the
        // only safe way to add a second _db-backed lookup alongside it.
        var nearbyInfrastructureProjects = await InfrastructureProjectProximity.FindNearbyAsync(_db, lat, lng, InfrastructureProjectProximity.DefaultRadiusMeters, cancellationToken);
        var nearbyTrafficCountStation = await TrafficCountStationProximity.FindNearestAsync(_db, lat, lng, TrafficCountStationProximity.DefaultRadiusMeters, cancellationToken);
        var nearestWater = await WaterRailwayProximity.FindNearestWaterAsync(_db, lat, lng, WaterRailwayProximity.DefaultSearchRadiusMeters, cancellationToken);
        var nearestRiver = await WaterRailwayProximity.FindNearestWaterAsync(_db, lat, lng, ChainTerrainRules.RiverExclusionMeters, cancellationToken, ["river", "riverbank"]);
        var nearestRailway = await WaterRailwayProximity.FindNearestRailwayAsync(_db, lat, lng, WaterRailwayProximity.DefaultSearchRadiusMeters, cancellationToken);
        var oportunidadScores = await LoadOportunidadScoresAsync(lat, lng, cancellationToken);
        var oportunidadSettings = await _oportunidadSettingsProvider.GetAsync(cancellationToken);

        var poiProximity = poiProximityTask.Result;
        var (transit, transitFailure) = transitTask.Result;
        var (nearbyRoads, roadsDataUnavailable, roadsFailure) = nearbyRoadsTask.Result;

        // Logged one at a time, only now that every parallel branch above has finished — never
        // from inside those branches themselves. Two or more of the lookups above commonly fail
        // in the same request (an Overpass outage hits roads AND transit together), and
        // LogDataSourceFailureAsync writes through the same scoped DbContext this method uses
        // for everything else; firing those writes concurrently throws ("a second operation was
        // started on this context instance before a previous operation completed"), which would
        // have silently dropped exactly the simultaneous-failure case this logging exists for.
        // PoiProximity's own per-category failures are logged by PoiProximityService itself (via
        // its own ILogger) rather than threaded back out here — each failed category is already
        // self-documenting in the response (Disponible: false), unlike the old single aggregate
        // flag this replaced.
        if (transitFailure is { } transitError)
        {
            await LogDataSourceFailureAsync("ViabilityAnalysis.Transit", transitError);
        }
        if (roadsFailure is { } roadsError)
        {
            await LogDataSourceFailureAsync("ViabilityAnalysis.Roads", roadsError);
        }

        // Measured against the nearest major road that actually has mapped geometry (needed to
        // pick two real points along it) rather than the listing's own lat/lng alone — a single
        // point has no "road segment" for Routes API to compute a travel time over.
        TrafficCondition? trafficCondition = null;
        var trafficRoad = nearbyRoads.FirstOrDefault(r => r.Geometry.Count >= 2);
        var trafficDataUnavailable = false;
        if (trafficRoad is not null)
        {
            try
            {
                var origin = trafficRoad.Geometry[0];
                var destination = trafficRoad.Geometry[^1];
                trafficCondition = await _googleTrafficService.GetTrafficConditionAsync(origin.Lat, origin.Lng, destination.Lat, destination.Lng, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Google traffic lookup failed at {Lat},{Lng}", lat, lng);
                trafficDataUnavailable = true;
                await LogDataSourceFailureAsync("ViabilityAnalysis.Traffic", ex);
            }
        }

        // Real drivable distance to the best-reachable nearby major road (up to MaxNearbyRoads
        // candidates, not just the geometrically nearest one — see
        // IGoogleTrafficService.GetBestRouteConnectivityAsync's own comment on why a river/closed
        // street can make the nearest candidate the worst real exit). Phase 1 (2026-12-15):
        // informational only — DetourRatio misfires on short straight-line distances (a normal
        // city-block turnaround already reads as 2-3x on a lot just ~150 m from the avenue), so
        // this is measured and shown but not yet turned into a score cap until real listings
        // (the río-adjacent one that prompted this included) calibrate what ratio, combined with
        // an absolute excess distance/time, actually signals a physical barrier rather than
        // ordinary city routing. See RequiresPavedStreetAccess's own comment for the related,
        // already-scored hard-street-surface rule this is meant to eventually sit alongside.
        RouteConnectivity? routeConnectivity = null;
        var routeConnectivityDataUnavailable = false;
        if (nearbyRoads.Count > 0)
        {
            try
            {
                // AccessPointLatitude/Longitude when captured (the lot's real vehicle entrance,
                // not necessarily where the main pin landed) — see Listing.AccessPointLatitude's
                // own comment. Candidates themselves (nearbyRoads, above) stay searched from the
                // main point: the access point is expected to sit within that same ~1500 m radius.
                var connectivityOriginLat = lot.AccessPointLatitude ?? lat;
                var connectivityOriginLng = lot.AccessPointLongitude ?? lng;
                routeConnectivity = await _googleTrafficService.GetBestRouteConnectivityAsync(connectivityOriginLat, connectivityOriginLng, nearbyRoads, cancellationToken);
                routeConnectivityDataUnavailable = routeConnectivity is null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Google route-connectivity lookup failed at {Lat},{Lng}", lat, lng);
                routeConnectivityDataUnavailable = true;
                await LogDataSourceFailureAsync("ViabilityAnalysis.RouteConnectivity", ex);
            }
        }

        var result = new ViabilityAnalysisDto
        {
            Lat = lat,
            Lng = lng,
            PopulationDataAvailable = population is not null,
            PopulationInRadius = effectivePopulation,
            CatchmentBarrierFraction = catchmentBarrierFraction < 1.0 ? catchmentBarrierFraction : null,
            SocioeconomicScore = population?.SocioeconomicScore,
            PoiProximity = poiProximity,
            NearbyTransit = transit,
            TransitDataUnavailable = transitFailure is not null,
            NearbyRoads = nearbyRoads,
            RoadsDataUnavailable = roadsDataUnavailable,
            TrafficCongestionLevel = trafficCondition?.Level,
            TrafficCongestionRoadName = trafficCondition is not null ? (trafficRoad!.Name ?? trafficRoad.Classification) : null,
            TrafficDataUnavailable = trafficDataUnavailable,
            NearbyInfrastructureProjects = nearbyInfrastructureProjects.Select(p => new NearbyInfrastructureProjectDto
            {
                Name = p.Name,
                Description = p.Description,
                Type = p.Type.ToString(),
                Status = p.Status.ToString(),
                DistanceMeters = p.DistanceMeters,
                AnnouncedDate = p.AnnouncedDate,
                ExpectedCompletionDate = p.ExpectedCompletionDate,
                SourceUrl = p.SourceUrl
            }).ToList(),
            NearbyTrafficCountStation = nearbyTrafficCountStation is { } station ? new NearbyTrafficCountStationDto
            {
                RouteName = station.RouteName,
                RouteKey = station.RouteKey,
                State = station.State,
                Tdpa = station.Tdpa,
                Period = station.Period,
                DistanceMeters = station.DistanceMeters
            } : null,
            NearestWaterFeature = nearestWater is { } water ? new NearbyWaterFeatureDto
            {
                Name = water.Name,
                Fclass = water.Fclass,
                DistanceMeters = (int)Math.Round(water.DistanceMeters)
            } : null,
            NearestRailway = nearestRailway is { } railway ? new NearbyRailwayDto
            {
                Name = railway.Name,
                Fclass = railway.Fclass,
                DistanceMeters = (int)Math.Round(railway.DistanceMeters)
            } : null,
            RouteConnectivity = routeConnectivity is { } connectivity ? new RouteConnectivityDto
            {
                RoadName = connectivity.RoadName,
                DistanceMeters = connectivity.DistanceMeters,
                DurationSeconds = connectivity.DurationSeconds,
                StraightLineMeters = connectivity.StraightLineMeters,
                DetourRatio = connectivity.DetourRatio
            } : null,
            RouteConnectivityDataUnavailable = routeConnectivityDataUnavailable
        };

        var deadEnd = await deadEndTask;

        // Shared across every criterion scored below (not reset per-criterion) — see
        // MaxPlacesCallsPerAnalysis's own comment for why the budget is per-analysis, not per-giro.
        var placesCallBudget = new PlacesCallBudget(MaxPlacesCallsPerAnalysis);
        // Each giro judges the population inside its own radius; looked up once per distinct one.
        var byRadius = new Dictionary<int, (PopulationDensityDto? Population, double Fraction)>();
        // A competitor rules a giro out, a synergy only nudges its score, so the priority giros' and
        // chains' competitors are looked up before anything else can spend the Places budget. One at a
        // time: the budget isn't thread-safe. A failed lookup stays in its task until that giro is scored.
        var chainCompetitors = new Dictionary<BusinessTypeCriteria, Task<(List<DenueEstablishment>, string?, string?, DateOnly?)>>();
        foreach (var chain in ChainTerrainRules.BudgetOrder(criteria).Where(c =>
            (ChainTerrainRules.PriorityKeys.Contains(c.Key) || ChainTerrainRules.IsChain(c)) && c.CompetitorExclusionRadiusMeters is not null))
        {
            var lookup = LookupCompetitorsAsync(chain, lat, lng, lot.Places, placesCallBudget, cancellationToken);
            await Task.WhenAny(lookup);
            chainCompetitors[chain] = lookup;
        }

        // Scored in the same order, so what's left goes to their synergies before the other giros.
        var scored = new Dictionary<BusinessTypeCriteria, BusinessViabilityDto>();
        foreach (var criterion in ChainTerrainRules.BudgetOrder(criteria))
        {
            var radiusMeters = criterion.PopulationRadiusKm is { } km and > 0
                ? (int)Math.Round(km * 1000)
                : PopulationDensityService.DefaultRadiusMeters;
            if (!byRadius.TryGetValue(radiusMeters, out var inRadius))
            {
                inRadius = await LoadPopulationAsync(lat, lng, radiusMeters, cancellationToken);
                byRadius[radiusMeters] = inRadius;
            }
            scored[criterion] = await ScoreBusinessAsync(
                criterion, lat, lng, lot, inRadius.Population, Reachable(inRadius.Population, inRadius.Fraction), inRadius.Fraction, trafficCondition?.Level, nearbyTrafficCountStation is not null,
                nearbyFraccionamientos, poiProximity, oportunidadScores, oportunidadSettings.VialidadWeight, nearestWater, synergyRules, placesCallBudget, chainCompetitors.GetValueOrDefault(criterion), deadEnd, nearestRiver, cancellationToken);
        }

        // Listed in catalog order, whatever order they were scored in.
        result.Businesses.AddRange(criteria.Select(c => scored[c]));

        return result;
    }

    private const int TransitSearchRadiusMeters = 800;
    // Per classification (e.g. "Parada de autobús" vs. "Central de autobuses"), same reasoning as
    // the old combined TrafficGenerators cap this replaced — a stretch of road with many bus stops
    // shouldn't crowd out every other category on the map.
    private const int MaxTransitPerClassification = 2;

    private async Task<(List<TrafficGeneratorDto> Generators, Exception? Error)> FindTransitGeneratorsAsync(double lat, double lng, CancellationToken cancellationToken)
    {
        try
        {
            var transit = await _roadNetworkService.FindTransitNearbyAsync(lat, lng, TransitSearchRadiusMeters, cancellationToken);
            var generators = transit
                .Select(t => new TrafficGeneratorDto
                {
                    Name = t.Name ?? t.Classification,
                    DistanceMeters = (int)Math.Round(GeoFactory.DistanceMeters(lat, lng, t.Lat, t.Lng)),
                    Category = t.Classification,
                    Lat = t.Lat,
                    Lng = t.Lng
                })
                .GroupBy(g => g.Category)
                .SelectMany(g => g.OrderBy(x => x.DistanceMeters).Take(MaxTransitPerClassification))
                .OrderBy(g => g.DistanceMeters)
                .ToList();
            return (generators, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Overpass transit lookup failed at {Lat},{Lng}", lat, lng);
            return (new List<TrafficGeneratorDto>(), ex);
        }
    }

    private const int RoadSearchRadiusMeters = 1500;
    private const int MaxNearbyRoads = 3;

    private async Task<(List<NearbyRoadDto> Roads, bool Failed, Exception? Error)> FindNearbyRoadsAsync(double lat, double lng, CancellationToken cancellationToken)
    {
        try
        {
            var roads = await _roadNetworkService.FindMajorRoadsNearbyAsync(lat, lng, RoadSearchRadiusMeters, cancellationToken);
            var result = roads
                .Select(r => new NearbyRoadDto
                {
                    Name = r.Name,
                    Classification = r.Classification,
                    DistanceMeters = (int)Math.Round(GeoFactory.DistanceMeters(lat, lng, r.Lat, r.Lng)),
                    Lat = r.Lat,
                    Lng = r.Lng,
                    Geometry = (r.Geometry ?? Array.Empty<(double Lat, double Lng)>()).Select(p => new LatLngDto { Lat = p.Lat, Lng = p.Lng }).ToList()
                })
                .OrderBy(r => r.DistanceMeters)
                .Take(MaxNearbyRoads)
                .ToList();
            return (result, false, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Overpass road lookup failed at {Lat},{Lng}", lat, lng);
            return (new List<NearbyRoadDto>(), true, ex);
        }
    }

    // Radius a new housing development's demand realistically reaches a nearby storefront within
    // — a resident walks or takes a short drive to their neighborhood pharmacy/cafetería, not
    // across town. Also used by AppreciationPotentialService's new-development signal, via the
    // shared FraccionamientoProximity.FindNearbyAsync helper below.
    private const double NearbyFraccionamientoRadiusMeters = 2000;

    private Task<List<NearbyFraccionamiento>> FindNearbyFraccionamientosAsync(double lat, double lng, CancellationToken cancellationToken) =>
        FraccionamientoProximity.FindNearbyAsync(_db, lat, lng, NearbyFraccionamientoRadiusMeters, cancellationToken);

    // Every precomputed OportunidadScore row for the AGEB containing this point, keyed by giro —
    // one query covering every business type at once, same "look up the AGEB containing the
    // point" shape ResidentialAnalysisService.ScoreAppreciationAsync already uses for its own
    // appreciation-potential signal. Deliberately reads only the precomputed table — no live
    // Huff/DENUE/Overpass fallback here (see BusinessViabilityDto.OportunidadPuntaje's own
    // comment for why a single point can't produce a real percentile on its own).
    private async Task<Dictionary<string, OportunidadScore>> LoadOportunidadScoresAsync(double lat, double lng, CancellationToken cancellationToken)
    {
        try
        {
            var point = GeoFactory.Instance.CreatePoint(new Coordinate(lng, lat));
            var ageb = await _db.AgebPopulations.AsNoTracking().FirstOrDefaultAsync(a => a.Boundary.Contains(point), cancellationToken);
            if (ageb is null) return new Dictionary<string, OportunidadScore>();

            var scores = await _db.OportunidadScores.AsNoTracking().Where(s => s.Cvegeo == ageb.Cvegeo).ToListAsync(cancellationToken);
            return scores.ToDictionary(s => s.GiroKey);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Oportunidad lookup failed during viability analysis at {Lat},{Lng}", lat, lng);
            return new Dictionary<string, OportunidadScore>();
        }
    }

    // Who competes with this giro inside its own radius: DENUE, then (budget permitting) Places when
    // DENUE has nothing. A DENUE failure is thrown for ScoreBusinessAsync to report.
    private async Task<(List<DenueEstablishment> Establishments, string? Source, string? NotEvaluated, DateOnly? CheckedOn)> LookupCompetitorsAsync(
        BusinessTypeCriteria criterion, double lat, double lng, PlacesScope scope, PlacesCallBudget placesCallBudget, CancellationToken cancellationToken)
    {
        var establishments = await _denueService.ListChainAsync(criterion.DenueSearchTerm, lat, lng, criterion.CompetitorExclusionRadiusMeters!.Value, cancellationToken);

        // Stores verified by hand add to the count, but never stand in for asking Google: only what
        // DENUE itself registers does that.
        var verified = establishments.Where(VerifiedStores.IsVerified).ToList();
        List<DenueEstablishment> WithVerified(List<DenueEstablishment> google) =>
            verified.Count == 0 ? google : VerifiedStores.DropDuplicates(google.Concat(verified).ToList());

        // DENUE's census lags real openings — confirmed live, 2026-12-01, a Tiendas 3B
        // that genuinely exists (and shows on Google Maps) wasn't registered in DENUE at
        // all yet. Only tried when DENUE found literally nothing: never doubles the call
        // (and its cost) for the common case where DENUE already answered, and never
        // merges DENUE's own entries with Google's (verified stores are merged below, by distance).
        // notEvaluated says why a Places check we wanted never got an answer (budget already spent, or
        // the call failed) — distinct from "DENUE already found something" (establishments.Count
        // > 0, never even tries Places) and from a genuine empty Places result. Needed so an
        // unchecked giro reports "no se pudo evaluar" below instead of a false "sin
        // competidores", which would silently clear a hard disqualifier (competitorDisqualifiers,
        // forces Score to 0) for a competitor we simply never looked for.
        string? notEvaluated = null;
        string? source = null;
        DateOnly? checkedOn = null;
        if (establishments.Count == verified.Count && criterion.UsesGooglePlaces)
        {
            var radius = criterion.CompetitorExclusionRadiusMeters!.Value;
            try
            {
                // What Google already answered is used by everyone, a "none" included, without asking again.
                var stored = await _placesService.StoredNearbyAsync(criterion.DenueSearchTerm, lat, lng, radius, cancellationToken);
                if (stored is not null)
                {
                    (establishments, source, checkedOn) = (WithVerified(stored.Places), "google_places", stored.CheckedOn);
                }
                else if (!scope.Includes(criterion.Key))
                {
                    notEvaluated = "Sin verificar: DENUE no registra competidores y no se ha consultado en Google.";
                }
                else if (placesCallBudget.TryConsume())
                {
                    var google = ChainNameFilter.Apply(criterion.DenueSearchTerm, await _placesService.SearchNearbyAsync(criterion.DenueSearchTerm, lat, lng, radius, cancellationToken));
                    if (google.Count == 0 && !_placesService.IsEnabled) notEvaluated = "Sin verificar: no se consultó en Google.";
                    else
                    {
                        establishments = WithVerified(google);
                        source = "google_places";
                        checkedOn = (await _placesService.StoredNearbyAsync(criterion.DenueSearchTerm, lat, lng, radius, cancellationToken))?.CheckedOn;
                    }
                }
                else
                {
                    notEvaluated = "No se pudo evaluar: se alcanzó el límite de consultas externas para este análisis.";
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Google Places competitor fallback failed for {Key} at {Lat},{Lng}", criterion.Key, lat, lng);
                notEvaluated = "No se pudo evaluar: no se pudo completar la consulta externa.";
            }
        }

        // A verified store is a known competitor, so the giro is evaluated with or without Google.
        if (verified.Count > 0) notEvaluated = null;

        return (establishments, source, notEvaluated, checkedOn);
    }

    private async Task<BusinessViabilityDto> ScoreBusinessAsync(
        BusinessTypeCriteria criterion,
        double lat,
        double lng,
        ViabilityLotContext lot,
        PopulationDensityDto? population,
        int? effectivePopulation,
        double catchmentBarrierFraction,
        TrafficCongestionLevel? trafficCongestion,
        bool hasNearbyTrafficCountStation,
        List<NearbyFraccionamiento> nearbyFraccionamientos,
        List<PoiCategoryResultDto> poiProximity,
        Dictionary<string, OportunidadScore> oportunidadScores,
        double vialidadWeight,
        NearbyWaterFeature? nearestWater,
        List<BusinessSynergyRule> synergyRules,
        PlacesCallBudget placesCallBudget,
        Task<(List<DenueEstablishment>, string?, string?, DateOnly?)>? prefetchedCompetitors,
        bool? deadEnd,
        NearbyWaterFeature? nearestRiver,
        CancellationToken cancellationToken)
    {
        var checks = new List<ViabilityCheckDto>();
        // Every graded (non pass/fail) adjustment behind the final Score — surfaced to the
        // frontend (BusinessViabilityDto.ScoreAdjustments) as a transparent legend instead of a
        // number nobody can trace back to a reason.
        var scoreAdjustments = new List<ScoreAdjustmentDto>();
        // Checks that are shown to the visitor but never scored either way — today just the
        // "Tipo de vialidad" line added when a criterion doesn't care about road type but the
        // vialidad happens to be known anyway (pure FYI). Kept separate from `checks` so the
        // scoring loop below can safely treat every entry in `checks` with Passed == null as a
        // missing-data penalty without also penalizing this one, which was never meant to pass
        // or fail. See its own call site for why it belongs here instead of in `checks`.
        var informationalChecks = new List<ViabilityCheckDto>();
        var hardBlockers = new List<string>();
        // Stricter than hardBlockers below (SevereHardBlockerScoreCap, not HardBlockerScoreCap) —
        // for a problem that isn't just "serious" but makes the business model itself impossible
        // regardless of population (see RequiresPavedStreetAccess's own comment), not merely a
        // legal/risk caveat that still leaves some viability.
        var severeBlockers = new List<string>();
        // Unlike hardBlockers above (which caps the score at HardBlockerScoreCap — a serious
        // problem, but one that might still leave some viability), failing the lot's own minimum
        // frontage/size is disqualifying on its own: a business type simply doesn't fit on a lot
        // smaller than its stated minimum, so the score is forced to exactly 0 regardless of how
        // well every other check did. Only set when the value is actually KNOWN and fails — a
        // missing value is a "no se pudo evaluar" row (see below), not a failure.
        var sizeDisqualifiers = new List<string>();
        // Same "forced to exactly 0" treatment as sizeDisqualifiers, for a different reason: a
        // direct same-giro/same-chain competitor already inside the exclusion radius (see below,
        // CompetitorExclusionRadiusMeters) — not merely capped (tried 2026-12-17, then rejected:
        // a cap could still be read as "still worth a look", which isn't the point when there's
        // already a known competitor this close).
        var competitorDisqualifiers = new List<string>();

        // Every criterion has a real MinFrontageMeters/MinLotSizeSqm (non-nullable), so these two
        // always apply — unlike e.g. PrefersCornerLot, there's no "this business type doesn't
        // care" case to distinguish from "we don't know." A missing value is reported as
        // unevaluated (Passed = null) rather than omitted, so a visitor can tell "not evaluated"
        // apart from "evaluated and fine". A missing frontage doesn't count against the score; a
        // missing lot size disqualifies (see its own branch below), like one known to be too small.
        if (lot.FrontageMeters is { } frontage)
        {
            var passed = frontage >= criterion.MinFrontageMeters;
            checks.Add(new ViabilityCheckDto
            {
                Label = "Frente del terreno",
                Passed = passed,
                Detail = $"{frontage:0.#} m de frente ({(passed ? "cumple" : "no cumple")} el mínimo de {criterion.MinFrontageMeters:0.#} m)."
            });
            if (!passed) sizeDisqualifiers.Add($"frente de {frontage:0.#} m por debajo del mínimo de {criterion.MinFrontageMeters:0.#} m");
        }
        else
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Frente del terreno",
                Passed = null,
                Detail = "No se pudo evaluar: el predio no tiene registrado su frente (metros de frente a la calle)."
            });
        }

        if (lot.LotSizeSqm is { } lotSize)
        {
            // Below the minimum is disqualifying (sizeDisqualifiers, forces the score to 0 — see
            // its own comment above): the giro simply doesn't fit on a smaller lot. Above the
            // maximum (when this giro has one at all — see BusinessTypeCriteria.MaxLotSizeSqm) is
            // treated as an ordinary failed check instead: extra land past what the giro needs is
            // inefficient, not infeasible, so it lowers the ratio like any other failed check
            // rather than zeroing the score the way being too SMALL does.
            var belowMin = lotSize < criterion.MinLotSizeSqm;
            var aboveMax = criterion.MaxLotSizeSqm is { } maxLotSize && lotSize > maxLotSize;
            var passed = !belowMin && !aboveMax;
            string detail;
            if (belowMin)
            {
                detail = $"{lotSize:0.#} m² (no cumple el mínimo de {criterion.MinLotSizeSqm:0.#} m²).";
                sizeDisqualifiers.Add($"superficie de {lotSize:0.#} m² por debajo del mínimo de {criterion.MinLotSizeSqm:0.#} m²");
            }
            else if (aboveMax)
            {
                detail = $"{lotSize:0.#} m² — excede el máximo recomendado de {criterion.MaxLotSizeSqm:0.#} m² para este giro; gran parte del predio quedaría sin usar.";
            }
            else
            {
                detail = $"{lotSize:0.#} m² (cumple el mínimo de {criterion.MinLotSizeSqm:0.#} m²).";
            }
            checks.Add(new ViabilityCheckDto { Label = "Superficie del terreno", Passed = passed, Detail = detail });
        }
        else
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Superficie del terreno",
                Passed = false,
                Detail = "El predio no tiene registrada su superficie de terreno; sin ese dato ningún giro califica."
            });
            // Unlike every other missing value: each giro has a minimum lot size, and without the
            // surface there's no telling whether the business would even fit.
            sizeDisqualifiers.Add("superficie del terreno sin registrar");
        }

        // Density/buildable-area — only for criteria that actually care (MinCusRatio set, e.g.
        // "Edificio de Departamentos"); most of the catalog (a single-story storefront) has no
        // opinion on how many floors zoning allows, so this stays entirely absent for them, same
        // as PrefersCornerLot below — that's "not applicable," not "missing data."
        if (criterion.MinCusRatio is { } minCus)
        {
            if (lot.CusCoefficient is { } cus)
            {
                var passed = cus >= minCus;
                var buildableText = lot.LotSizeSqm is { } sizeForCus ? $" (~{sizeForCus * cus:N0} m² de construcción permitidos)" : "";
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Capacidad de construcción (CUS)",
                    Passed = passed,
                    Detail = $"CUS de {cus:0.##}{buildableText} ({(passed ? "cumple" : "no cumple")} el mínimo de {minCus:0.##} para este giro)."
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Capacidad de construcción (CUS)",
                    Passed = null,
                    Detail = "No se pudo evaluar: el predio no tiene registrado su CUS (coeficiente de utilización de suelo), necesario para estimar cuántos m² de construcción permite."
                });
            }
        }

        // Zoning-allowed height — only scored for criteria with a stated minimum (e.g. CEDIS
        // Tiendas 3B needs 9 m clear height); most of the catalog has no opinion on this, same
        // "not applicable" vs. "missing data" split as CUS/corner-lot above.
        if (criterion.MinBuildingHeightMeters is { } minHeight)
        {
            if (lot.MaxHeightMeters is { } maxHeight)
            {
                var passed = maxHeight >= minHeight;
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Altura permitida",
                    Passed = passed,
                    Detail = $"Uso de suelo permite construir hasta {maxHeight:0.#} m ({(passed ? "cumple" : "no cumple")} el mínimo de {minHeight:0.#} m que requiere este giro)."
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Altura permitida",
                    Passed = null,
                    Detail = "No se pudo evaluar: el predio no tiene registrada la altura máxima de construcción que permite su uso de suelo."
                });
            }
        }

        // Only scored for criteria with a stated minimum — a missing/low parking count is an
        // ordinary failed check (not a disqualifier like frontage/lot size), since this is rarely
        // filled in yet for raw land and most commercial giros can add parking during build-out.
        if (criterion.MinParkingSpaces is { } minParking)
        {
            if (lot.ParkingSpaces is { } parkingSpaces)
            {
                var passed = parkingSpaces >= minParking;
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Estacionamiento",
                    Passed = passed,
                    Detail = $"{parkingSpaces} cajones registrados ({(passed ? "cumple" : "no cumple")} el mínimo de {minParking} para este giro)."
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Estacionamiento",
                    Passed = null,
                    Detail = "No se pudo evaluar: el predio no tiene registrado su número de cajones de estacionamiento."
                });
            }
        }

        // Shape preference, same null/true/false "not applicable vs. unevaluated" split as
        // PrefersCornerLot below — no giro in this catalog sets this to false (none actively
        // prefers an irregular lot) today, but the field stays nullable (and the Detail text
        // branches on requiresRegular, not just isRegular) so a future admin edit setting it to
        // false via the PUT endpoint reads correctly instead of claiming the opposite preference.
        if (criterion.RequiresRegularShape is { } requiresRegular)
        {
            if (lot.LotShape is { } shape)
            {
                var isRegular = shape == LotShapeType.Regular;
                var passed = requiresRegular == isRegular;
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Forma del terreno",
                    Passed = passed,
                    Detail = requiresRegular
                        ? (isRegular ? "Forma regular (rectangular/cuadrada), como se prefiere para este giro." : "Forma irregular; este giro suele requerir una forma regular (rectangular/cuadrada).")
                        : (isRegular ? "Forma regular; este giro suele preferir una forma irregular." : "Forma irregular, como se prefiere para este giro.")
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Forma del terreno",
                    Passed = null,
                    Detail = "No se pudo evaluar: no se reportó la forma del terreno."
                });
            }
        }

        // Corner-lot preference is genuinely "not applicable" for criteria with PrefersCornerLot
        // left null (no opinion either way) — that case correctly stays silent, same reasoning as
        // the CUS check above. Only once the criterion DOES have a preference does a missing
        // IsCornerLot value become something worth flagging as unevaluated.
        if (criterion.PrefersCornerLot is { } prefersCorner)
        {
            if (lot.IsCornerLot is { } isCorner)
            {
                var passed = prefersCorner == isCorner;
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Esquina",
                    Passed = passed,
                    Detail = prefersCorner
                        ? (isCorner ? "Es esquina, como se prefiere para este giro." : "No es esquina; este giro suele preferir una ubicación en esquina.")
                        : (isCorner ? "Es esquina; este giro suele preferir evitarla (más tráfico/ruido)." : "No es esquina, como se prefiere para este giro.")
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Esquina",
                    Passed = null,
                    Detail = "No se pudo evaluar: no se reportó si el predio está en esquina."
                });
            }
        }

        // Unlike every check above, this one has no "fail" state: a single frontage is just the
        // normal case, not a deficiency, so a listing reporting only one (or not reporting a
        // count at all) simply doesn't get this check added — it isn't penalized for lacking a
        // bonus. Extra street frontage (most commonly a corner lot, but a through-lot spanning a
        // whole block can have more) is a genuine advantage for nearly any business — more
        // visibility and more possible access points — regardless of that type's specific
        // preferences, so this is scored the same way for every criterion rather than being
        // gated behind a per-type "prefers multiple frontages" flag the way corner-lot is.
        if (lot.StreetFrontageCount is { } frontageCount && frontageCount >= 2)
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Frentes múltiples",
                Passed = true,
                Detail = $"{frontageCount} frentes a la calle — más visibilidad y opciones de acceso."
            });
        }

        if (criterion.RequiresThroughTraffic)
        {
            // Only a confirmed closed street is scored: an open or unknown one is shown as FYI, so
            // it neither raises the score nor counts as missing data.
            var check = new ViabilityCheckDto
            {
                Label = "Tránsito de paso",
                Passed = deadEnd is { } closed ? !closed : null,
                Detail = deadEnd switch
                {
                    true => "Calle cerrada: sin tránsito de paso, del que depende este giro.",
                    false => "La calle del predio tiene salida.",
                    null => "Sin verificar: no se sabe si la calle del predio tiene salida."
                }
            };
            (deadEnd == true ? checks : informationalChecks).Add(check);
            if (deadEnd == true) hardBlockers.Add("calle cerrada, sin tránsito de paso");
        }

        // RequiresPavedStreetAccess must reach this branch even for a criterion that doesn't
        // PrefersPrimaryRoadAccess (bank_branch: needs paved street for customers to drive in, but
        // doesn't specifically need to sit on a busy avenue — see its own seed row's comment) —
        // found 2026-12-15 on a live bank_branch listing scoring 100% on an admitted dirt street,
        // because this whole block, hard-block included, was gated on PrefersPrimaryRoadAccess
        // alone. The separate "Tipo de vialidad" check further below stays gated on
        // PrefersPrimaryRoadAccess only — that one really is about preferring an avenida principal,
        // which bank_branch's seed still doesn't claim.
        if (criterion.PrefersPrimaryRoadAccess || criterion.RequiresPavedStreetAccess)
        {
            if (lot.HasPavedStreet is { } pavedStreet)
            {
                // RequiresPavedStreetAccess only fires here (never on unknown data — lot.HasPavedStreet
                // is a confirmed, non-null false) and only caps the score, it doesn't zero it: the lot
                // itself may still work for a different business type that doesn't need delivery trucks.
                var severeAccessBlock = !pavedStreet && criterion.RequiresPavedStreetAccess;
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Acceso vehicular",
                    Passed = pavedStreet,
                    Detail = pavedStreet
                        ? "Calle pavimentada con acceso vehicular."
                        : severeAccessBlock
                            ? "Sin calle pavimentada — este giro depende de camiones de reparto pesado (CEDIS, proveedores) y de tráfico vehicular de paso; una calle de terracería lo hace inviable sin importar la población cercana."
                            : "Sin calle pavimentada — este giro depende fuertemente del acceso vehicular."
                });
                if (severeAccessBlock)
                {
                    severeBlockers.Add("calle sin pavimentar — impide el acceso de camiones de reparto pesado");
                }
            }
            else if (lot.HasVehicleAccess is { } vehicleAccessFallback)
            {
                // HasPavedStreet specifically isn't known, but the more general HasVehicleAccess
                // is — same fallback the pre-restructure code used (falling into its own
                // `else if (lot.HasVehicleAccess is not null)` branch below in the old shape).
                // Losing this would mean a lot with real, known vehicle-access data reports as
                // merely "unevaluated" instead of using the data that's actually there.
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Acceso vehicular",
                    Passed = vehicleAccessFallback,
                    Detail = vehicleAccessFallback ? "El predio tiene acceso vehicular." : "El predio no reporta acceso vehicular."
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Acceso vehicular",
                    Passed = null,
                    Detail = "No se pudo evaluar: no se reportó si la calle está pavimentada ni si el predio tiene acceso vehicular."
                });
            }
        }
        else
        {
            // Even when this business type doesn't specifically prefer a primary road, every
            // business needs SOME vehicle access — a lot that's landlocked is a problem
            // regardless of giro, so this still gets checked, just not weighted as heavily.
            if (lot.HasVehicleAccess is { } vehicleAccess)
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Acceso vehicular",
                    Passed = vehicleAccess,
                    Detail = vehicleAccess ? "El predio tiene acceso vehicular." : "El predio no reporta acceso vehicular."
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Acceso vehicular",
                    Passed = null,
                    Detail = "No se pudo evaluar: no se reportó si el predio tiene acceso vehicular."
                });
            }
        }

        // Only scored pass/fail for road-dependent giros (same gate as the paved-street check
        // above) — for a business type that doesn't particularly care about road type, a known
        // PrimaryVialidadType is still shown as information (Passed left null), but there's
        // nothing to flag as "missing" since it was never going to be scored either way.
        if (criterion.PrefersPrimaryRoadAccess)
        {
            if (lot.PrimaryVialidadType is { } vialidad)
            {
                var onAvenidaPrincipal = vialidad == VialidadType.AvenidaPrincipal;
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Tipo de vialidad",
                    Passed = onAvenidaPrincipal,
                    Detail = $"Vialidad reportada: {VialidadLabel(vialidad)} ({(onAvenidaPrincipal ? "ideal" : "este giro suele preferir una avenida principal")})."
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Tipo de vialidad",
                    Passed = null,
                    Detail = "No se pudo evaluar: no se reportó el tipo de vialidad frente al predio."
                });
            }
        }
        else if (lot.PrimaryVialidadType is { } vialidadInfo)
        {
            informationalChecks.Add(new ViabilityCheckDto { Label = "Tipo de vialidad", Passed = null, Detail = $"Vialidad reportada: {VialidadLabel(vialidadInfo)}." });
        }

        // Live congestion on the nearest major road (Google Routes API, see
        // ViabilityAnalysisService.AnalyzeAsync) — only scored for criteria with a stated
        // PrefersHighTraffic opinion; same "not applicable" vs. "missing data" distinction as
        // PrefersCornerLot/CUS above. A null congestion level here means either no nearby road
        // had mapped geometry to measure, or the lookup failed — both read as "no se pudo
        // evaluar" since a visitor can't tell them apart anyway.
        //
        // Dropped to informational (never scored) when a real nearby TDPA reading exists
        // (NearbyTrafficCountStation, shown in its own report section): congestion measures how
        // jammed a road is right now, not how many vehicles use it, so a busy-but-free-flowing
        // federal highway can legitimately show "low congestion" right next to a high TDPA figure
        // — confirmed on a real dev listing 2026-11-05. That's not a data error, but scoring this
        // giro against the weaker live proxy once a real volume measurement is available would
        // contradict it for no good reason, and inventing a per-giro minimum-TDPA threshold to
        // score against instead would repeat the unverified-threshold mistake corrected across
        // business_type_criteria the same day — so once real data exists, this becomes FYI only.
        if (criterion.PrefersHighTraffic is { } prefersHighTraffic)
        {
            if (hasNearbyTrafficCountStation)
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Tráfico vehicular",
                    Passed = null,
                    Detail = "No se pondera contra el nivel de congestión en tiempo real: hay un dato real de aforo vehicular (TDPA) cerca de este predio — ver la sección \"Tráfico vehicular medido\" más abajo."
                });
            }
            else if (trafficCongestion is { } congestion)
            {
                var isHighTraffic = congestion is TrafficCongestionLevel.Moderate or TrafficCongestionLevel.High;
                var passed = prefersHighTraffic == isHighTraffic;
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Tráfico vehicular",
                    Passed = passed,
                    Detail = prefersHighTraffic
                        ? (isHighTraffic ? $"Tráfico {CongestionLabel(congestion)} en la vía cercana — buena exposición para este giro." : "Tráfico bajo en la vía cercana; este giro suele beneficiarse de una calle más transitada.")
                        : (isHighTraffic ? $"Tráfico {CongestionLabel(congestion)} en la vía cercana; este giro suele preferir una ubicación más tranquila." : "Tráfico bajo en la vía cercana, como se prefiere para este giro.")
                });
            }
            else
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Tráfico vehicular",
                    Passed = null,
                    Detail = "No se pudo evaluar: no hay datos de tráfico en tiempo real para una vía cercana a este predio."
                });
            }
        }

        // Uso de suelo: every criterion has a real AcceptableLandUseCategories list, so (like
        // frontage/lot size above) this always applies — whether a business CAN legally operate
        // there is as fundamental as lot size, and an unknown land-use category is exactly the
        // kind of gap worth surfacing, not silently skipping.
        if (lot.LandUseCategoryName is { } landUse)
        {
            var acceptable = criterion.AcceptableLandUseCategories
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var passed = acceptable.Contains(landUse, StringComparer.OrdinalIgnoreCase);
            checks.Add(new ViabilityCheckDto
            {
                Label = "Uso de suelo",
                Passed = passed,
                Detail = passed
                    ? $"Uso de suelo \"{landUse}\" permite este giro."
                    : $"Uso de suelo \"{landUse}\" no es el típico para este giro (requiere trámite de cambio de uso de suelo)."
            });
        }
        else
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Uso de suelo",
                Passed = null,
                Detail = "No se pudo evaluar: el predio no tiene registrado su uso de suelo."
            });
        }

        // Utilities: any business needs these to operate, so this is one combined check (not
        // three) — a partial build-out (e.g. electricity but no drainage) still reads as
        // "missing services," not a technicality worth 3 separate lines. Only flagged as entirely
        // unevaluated when NONE of the three are known; a partial report (e.g. electricity known,
        // water/drainage not) is still scored on what IS known rather than treated as a gap.
        var utilityFlags = new[] { lot.HasPotableWater, lot.HasDrainage, lot.HasElectricity };
        if (utilityFlags.Any(f => f is not null))
        {
            var missing = new List<string>();
            if (lot.HasPotableWater == false) missing.Add("agua potable");
            if (lot.HasDrainage == false) missing.Add("drenaje");
            if (lot.HasElectricity == false) missing.Add("electricidad");
            var passed = missing.Count == 0;
            checks.Add(new ViabilityCheckDto
            {
                Label = "Servicios",
                Passed = passed,
                Detail = passed ? "Cuenta con agua potable, drenaje y electricidad." : $"Falta: {string.Join(", ", missing)}."
            });
        }
        else
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Servicios",
                Passed = null,
                Detail = "No se pudo evaluar: el predio no tiene registrados agua potable, drenaje ni electricidad."
            });
        }

        if (lot.Topography is { } topography)
        {
            var passed = topography == TopographyType.Plana;
            checks.Add(new ViabilityCheckDto
            {
                Label = "Topografía",
                Passed = passed,
                Detail = passed ? "Terreno plano." : "Terreno inclinado — puede elevar el costo de construcción para cualquier giro."
            });
        }
        else
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Topografía",
                Passed = null,
                Detail = "No se pudo evaluar: no se reportó la topografía del terreno."
            });
        }

        if (lot.IsFloodRiskZone is true)
        {
            checks.Add(new ViabilityCheckDto { Label = "Riesgo de inundación", Passed = false, Detail = "Zona de riesgo de inundación." });
            hardBlockers.Add("zona de riesgo de inundación");
        }
        else if (lot.IsFloodRiskZone is false)
        {
            checks.Add(new ViabilityCheckDto { Label = "Riesgo de inundación", Passed = true, Detail = "Sin riesgo de inundación reportado." });
        }
        else
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Riesgo de inundación",
                Passed = null,
                Detail = "No se pudo evaluar: no se reportó si el predio está en zona de riesgo de inundación."
            });
        }

        if (nearestWater is { } water && water.DistanceMeters <= WaterZonaFederalMeters)
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Zona federal (río/canal)",
                Passed = false,
                Detail = $"A {water.DistanceMeters:0.#} m de {(water.Name ?? "un cauce mapeado")} — dentro de los {WaterZonaFederalMeters:0.#} m de zona federal (Ley de Aguas Nacionales), terreno nacional no edificable/no titulable."
            });
            hardBlockers.Add($"zona federal de {(water.Name ?? "un cauce")} a {water.DistanceMeters:0.#} m");
        }

        // A row is added only where this giro doesn't already show one under the same subject.
        var terrainDisqualifiers = new List<string>();
        foreach (var disqualifier in ChainTerrainRules.Evaluate(criterion, nearestRiver, deadEnd, lot.HasPavedStreet))
        {
            terrainDisqualifiers.Add(disqualifier.Reason);
            var shownAs = disqualifier.Label == "Calle pavimentada" ? "Acceso vehicular" : disqualifier.Label;
            if (checks.Concat(informationalChecks).All(c => c.Label != disqualifier.Label && c.Label != shownAs))
            {
                informationalChecks.Add(new ViabilityCheckDto { Label = disqualifier.Label, Passed = false, Detail = disqualifier.Detail });
            }
        }

        var legalIssues = new List<string>();
        if (lot.IsFreeOfLiens == false) legalIssues.Add("gravámenes");
        if (lot.HasPropertyTaxDebt == true) legalIssues.Add("adeudo de predial");
        if (lot.HasWaterDebt == true) legalIssues.Add("adeudo de agua");
        if (legalIssues.Count > 0)
        {
            checks.Add(new ViabilityCheckDto { Label = "Situación legal", Passed = false, Detail = $"Pendiente: {string.Join(", ", legalIssues)}." });
            hardBlockers.Add($"situación legal pendiente ({string.Join(", ", legalIssues)})");
        }
        else if (lot.IsFreeOfLiens is not null || lot.HasPropertyTaxDebt is not null || lot.HasWaterDebt is not null)
        {
            checks.Add(new ViabilityCheckDto { Label = "Situación legal", Passed = true, Detail = "Sin gravámenes ni adeudos reportados." });
        }
        else
        {
            checks.Add(new ViabilityCheckDto
            {
                Label = "Situación legal",
                Passed = null,
                Detail = "No se pudo evaluar: no se reportaron gravámenes ni adeudos de predial/agua."
            });
        }

        if (criterion.PopulationRadiusKm is not null)
        {
            if (population is null)
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Población cercana",
                    Passed = null,
                    Detail = "Sin datos de población para esta ubicación (fuera de las zonas urbanas censadas que cubrimos hoy)."
                });
            }
            else
            {
                var pop = effectivePopulation ?? population.Population;
                var passed = criterion.MinPopulationInRadius is null || pop >= criterion.MinPopulationInRadius.Value;
                // CatchmentBarrier's own comment: a river/canal/vía férrea mapeado que de verdad
                // parte el primer kilómetro reduce cuánta de esa población es alcanzable sin cruzarlo —
                // se nota aquí en vez de mostrar el total crudo como si todo fuera igual de cercano.
                var barrierNote = catchmentBarrierFraction < 1.0
                    ? $" (ajustado de {population.Population:N0} por un río/canal/vía férrea en el primer kilómetro — queda ~{catchmentBarrierFraction:P0})."
                    : ".";
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Población cercana",
                    Passed = passed,
                    Detail = (criterion.MinPopulationInRadius is null
                        ? $"{pop:N0} habitantes estimados a {criterion.PopulationRadiusKm:0.##} km"
                        : $"{pop:N0} habitantes estimados a {criterion.PopulationRadiusKm:0.##} km ({(passed ? "cumple el mínimo recomendado de" : "por debajo del mínimo recomendado de")} {criterion.MinPopulationInRadius.Value:N0})") + barrierNote
                });
            }
        }

        // "Qué hay cerca" feeding the score, not just display — only for giros whose own
        // customers are walkable foot traffic (AnchorCategoryKeys set). A category that failed to
        // be checked (Disponible: false) is excluded from the count rather than treated as zero —
        // same "don't fabricate an absence we couldn't actually confirm" reasoning as every other
        // DENUE-backed check here.
        if (!string.IsNullOrWhiteSpace(criterion.AnchorCategoryKeys))
        {
            var anchorKeys = criterion.AnchorCategoryKeys.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var available = poiProximity.Where(p => anchorKeys.Contains(p.Key) && p.Disponible).ToList();
            if (available.Count == 0)
            {
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Generadores de tráfico cercanos",
                    Passed = null,
                    Detail = "No se pudo evaluar: no pudimos consultar el directorio de negocios cercanos en este momento."
                });
            }
            else
            {
                var nearbyAnchors = available.Sum(p => p.Count500m);
                var minAnchors = criterion.MinAnchorsNearby ?? 1;
                var passed = nearbyAnchors >= minAnchors;
                checks.Add(new ViabilityCheckDto
                {
                    Label = "Generadores de tráfico cercanos",
                    Passed = passed,
                    Detail = $"{nearbyAnchors} negocio(s) que generan tráfico peatonal (mercados, escuelas, comercio de barrio...) dentro de 500 m ({(passed ? "cumple" : "no cumple")} el mínimo recomendado de {minAnchors})."
                });
            }
        }

        var nearbyCompetitors = new List<NearbyBusinessDto>();
        string? competitorsDataSource = null;
        var competitionUnverified = false;
        if (criterion.CompetitorExclusionRadiusMeters is not null)
        {
            try
            {
                var (establishments, source, notEvaluated, checkedOn) = await (prefetchedCompetitors
                    ?? LookupCompetitorsAsync(criterion, lat, lng, lot.Places, placesCallBudget, cancellationToken));
                competitorsDataSource = source;
                competitionUnverified = notEvaluated is not null;

                // Still shown in informationalChecks (not checks) so it never dilutes the plain
                // pass/fail ratio below. A real competitor disqualifies the giro outright
                // (competitorDisqualifiers, forces Score to 0) rather than only subtracting points
                // or capping — a flat subtraction tried first (2026-12-17), then a cap tried right
                // after, could both still leave a lot with a real same-brand competitor a short
                // walk away looking "worth a look" (98%, then 45%). The user's call 2026-12-18: a
                // known direct competitor this close rules the giro out for this lot, period.
                var passed = establishments.Count == 0;
                informationalChecks.Add(new ViabilityCheckDto
                {
                    Label = "Competencia directa",
                    Passed = notEvaluated is null ? passed : null,
                    Detail = notEvaluated ?? (passed
                            ? $"Sin competidores de este giro registrados dentro de {criterion.CompetitorExclusionRadiusMeters.Value:N0} m."
                            : $"{establishments.Count} competidor(es) de este giro dentro de {criterion.CompetitorExclusionRadiusMeters.Value:N0} m.")
                        + (checkedOn is { } day ? $" Verificado en Google el {day.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)}." : "")
                });
                if (!passed && notEvaluated is null)
                {
                    competitorDisqualifiers.Add($"competencia directa de este giro a {establishments.Min(e => GeoFactory.DistanceMeters(lat, lng, e.Lat, e.Lng)):N0} m");
                }
                nearbyCompetitors = establishments
                    .Select(e => new NearbyBusinessDto { Name = e.Name, DistanceMeters = (int)Math.Round(GeoFactory.DistanceMeters(lat, lng, e.Lat, e.Lng)), Lat = e.Lat, Lng = e.Lng })
                    .OrderBy(e => e.DistanceMeters)
                    .Take(MaxNamedCompetitors)
                    .ToList();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "DENUE competitor lookup failed for {Key} at {Lat},{Lng}", criterion.Key, lat, lng);
                informationalChecks.Add(new ViabilityCheckDto
                {
                    Label = "Competencia directa",
                    Passed = null,
                    Detail = "No se pudo consultar el directorio de negocios en este momento."
                });
            }
        }

        // Bonus-only: a nearby new housing development is a leading demand signal for this
        // business type (see BusinessTypeCriteria.BenefitsFromNearbyResidentialGrowth), but its
        // absence says nothing bad — plenty of viable spots simply aren't next to a development
        // that happens to be in our catalog yet. So this check is only ever ADDED when it's true;
        // skipping it when there's nothing nearby (rather than adding a Passed = false row) keeps
        // it from ever pulling the applicable-count ratio down, which is exactly what "aumenta
        // pero no perjudica" (raise the score, never hurt it) requires from this signal.
        if (criterion.BenefitsFromNearbyResidentialGrowth && nearbyFraccionamientos.Count > 0)
        {
            var closest = nearbyFraccionamientos[0];
            var stageNote = string.IsNullOrWhiteSpace(closest.Stage) ? "" : $" ({closest.Stage})";
            checks.Add(new ViabilityCheckDto
            {
                Label = "Nuevo desarrollo residencial cercano",
                Passed = true,
                Detail = nearbyFraccionamientos.Count == 1
                    ? $"\"{closest.Name}\"{stageNote} a {closest.DistanceMeters:N0} m — nueva demanda residencial en la zona."
                    : $"{nearbyFraccionamientos.Count} desarrollos nuevos dentro de {NearbyFraccionamientoRadiusMeters:N0} m, el más cercano \"{closest.Name}\"{stageNote} a {closest.DistanceMeters:N0} m — nueva demanda residencial en la zona."
            });
        }

        // Co-tenancy (sección 8 del documento de referencia / Fase 0 de 2026-12-17 — ver
        // database/data-imports/cotenancy-coverage-check/). A rule only applies to the giro it was
        // written for (EvaluatedGiroKey == criterion.Key, exact match — no fallback to a chain's
        // generic key today, e.g. a rule seeded against "pharmacy" does NOT also apply to
        // "pharmacy_guadalajara": left as an explicit open question on BusinessSynergyRule's own
        // doc comment, not solved here). DENUE first (free) across every keyword variant (summed,
        // not deduplicated — an approximation, same spirit as every other "good enough" count in
        // this service); Places only when every DENUE keyword comes back empty, same
        // "fallback, never double-pay" pattern as the competitor check above. A lookup that finds
        // nothing is skipped silently (not scored either way) — same "don't fabricate an absence
        // we couldn't actually confirm" reasoning as every other check here, not a failure.
        foreach (var rule in synergyRules.Where(r => r.EvaluatedGiroKey == criterion.Key))
        {
            var keywords = rule.NearbyGiroKeywords.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (keywords.Length == 0) continue;

            // Each keyword variant is resolved independently — a transient DENUE failure on one
            // (e.g. "tacos" times out) must not discard a real count another variant already
            // found (e.g. "taqueria" returned 3). Only a keyword whose own lookup failed is
            // logged and skipped; the rule itself is never discarded wholesale for that reason.
            var nearbyCount = 0;
            foreach (var keyword in keywords)
            {
                try
                {
                    nearbyCount += await _denueService.CountNearbyAsync(keyword, lat, lng, rule.RadiusMeters, cancellationToken);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
                {
                    _logger.LogWarning(ex, "DENUE synergy lookup failed for rule {RuleId}, keyword {Keyword} at {Lat},{Lng}", rule.Id, keyword, lat, lng);
                }
            }
            if (nearbyCount == 0 && criterion.UsesGooglePlaces && lot.Places.Includes(criterion.Key) && placesCallBudget.TryConsume())
            {
                try
                {
                    var placesResults = await _placesService.SearchNearbyAsync(keywords[0], lat, lng, rule.RadiusMeters, cancellationToken);
                    nearbyCount = placesResults.Count;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
                {
                    _logger.LogWarning(ex, "Places synergy lookup failed for rule {RuleId}, keyword {Keyword} at {Lat},{Lng}", rule.Id, keywords[0], lat, lng);
                }
            }

            if (nearbyCount == 0) continue;

            switch (rule.EffectType)
            {
                case SynergyEffectType.Synergy:
                    scoreAdjustments.Add(new ScoreAdjustmentDto { Label = $"Sinergia: {rule.NearbyGiroLabel} cercana", Delta = rule.ScoreDelta ?? 0 });
                    checks.Add(new ViabilityCheckDto
                    {
                        Label = $"Sinergia: {rule.NearbyGiroLabel}",
                        Passed = true,
                        Detail = $"{nearbyCount} negocio(s) de este tipo dentro de {rule.RadiusMeters:N0} m — combinación favorable, no es competencia directa."
                    });
                    break;
                case SynergyEffectType.Cannibalization:
                    // Forzado a negativo en código, no por convención del dato — un ScoreDelta
                    // sembrado o editado por un admin en positivo (la forma natural de escribir
                    // "penaliza 15 puntos" es 15, no -15) sigue restando, nunca sumando.
                    scoreAdjustments.Add(new ScoreAdjustmentDto { Label = $"Canibalización: {rule.NearbyGiroLabel} cercana", Delta = -Math.Abs(rule.ScoreDelta ?? 0) });
                    checks.Add(new ViabilityCheckDto
                    {
                        Label = $"Canibalización: {rule.NearbyGiroLabel}",
                        Passed = false,
                        Detail = $"{nearbyCount} negocio(s) que compiten por el mismo cliente dentro de {rule.RadiusMeters:N0} m."
                    });
                    break;
                case SynergyEffectType.RegulatoryBlock:
                    severeBlockers.Add($"{rule.NearbyGiroLabel.ToLowerInvariant()} a menos de {rule.RadiusMeters:N0} m (restricción normativa)");
                    checks.Add(new ViabilityCheckDto
                    {
                        Label = $"Restricción normativa: {rule.NearbyGiroLabel}",
                        Passed = false,
                        Detail = $"{nearbyCount} negocio(s) dentro de {rule.RadiusMeters:N0} m — combinación no permitida por normatividad municipal típica."
                    });
                    break;
            }
        }

        // A missing value (Passed == null) is excluded from both sides of the ratio — a listing
        // we mostly don't have data for shows a score based only on what IS known, rather than
        // that gap counting as a failure. `informationalChecks` (declared above) was already
        // out of `checks` entirely, so it's excluded the same way automatically.
        var applicable = checks.Where(c => c.Passed is not null).ToList();
        var rawScore = applicable.Count == 0 ? 0 : (int)Math.Round(100.0 * applicable.Count(c => c.Passed!.Value) / applicable.Count);
        // Co-tenancy's ScoreDelta is an explicit additive adjustment, not another entry in the
        // pass/fail ratio above — see BusinessSynergyRule's own doc comment for why (it's a
        // graded +/- signal, not a binary check). Clamped the same way the final Score is clamped
        // elsewhere in this service.
        rawScore = Math.Clamp(rawScore + scoreAdjustments.Sum(a => a.Delta), 0, 100);
        // The tighter cap wins when both apply (e.g. a río-adjacent lot that's also on an unpaved
        // street) — same list order (severe first) carries into ScoreCapReason below.
        var cappedSeverely = severeBlockers.Count > 0 && rawScore > SevereHardBlockerScoreCap;
        var capped = !cappedSeverely && hardBlockers.Count > 0 && rawScore > HardBlockerScoreCap;
        var disqualified = sizeDisqualifiers.Count > 0 || competitorDisqualifiers.Count > 0 || terrainDisqualifiers.Count > 0;
        var disqualifications = new List<string>();
        if (sizeDisqualifiers.Count > 0) disqualifications.Add($"No cumple el mínimo requerido: {string.Join("; ", sizeDisqualifiers)}.");
        if (competitorDisqualifiers.Count > 0) disqualifications.Add($"Descartado por competencia directa de este giro: {string.Join("; ", competitorDisqualifiers)}.");
        if (terrainDisqualifiers.Count > 0) disqualifications.Add($"Descartado por el terreno: {string.Join("; ", terrainDisqualifiers)}.");
        var allBlockers = severeBlockers.Concat(hardBlockers).ToList();

        // Null together when the admin hasn't recomputed this giro yet — see
        // BusinessViabilityDto.OportunidadPuntaje's own comment.
        double? oportunidadPuntaje = null;
        double? oportunidadConfianza = null;
        string? oportunidadExplanation = null;
        if (oportunidadScores.TryGetValue(criterion.Key, out var oScore) && oScore.DemandaPercentil is not null)
        {
            oportunidadPuntaje = OportunidadScoring.Blend(oScore.DemandaPercentil, oScore.VialidadScore, vialidadWeight);
            oportunidadConfianza = OportunidadScoring.Confianza(oScore.PoblacionVecindad, oScore.NeighborCount, oScore.OfertaVecindad, oScore.VialidadScore);
            oportunidadExplanation = OportunidadScoring.Explanation(oScore.PoblacionVecindad, oScore.OfertaVecindad, oScore.OfertaEnPoligono, oScore.OfertaDataSource, oScore.HuffCapturedDemand, oScore.VialidadExplanation, regionWide: true, oScore.SameBrandNearby);
        }

        return new BusinessViabilityDto
        {
            Key = criterion.Key,
            CompetitionUnverified = competitionUnverified,
            DisplayName = criterion.DisplayName,
            IsChain = ChainTerrainRules.IsChain(criterion),
            Score = disqualified ? 0 : (cappedSeverely ? SevereHardBlockerScoreCap : (capped ? HardBlockerScoreCap : rawScore)),
            ScoreCapReason = disqualified
                ? string.Join(" ", disqualifications)
                : ((cappedSeverely || capped) ? $"Limitado por: {string.Join("; ", allBlockers)}." : null),
            Checks = checks.Concat(informationalChecks).ToList(),
            NearbyCompetitors = nearbyCompetitors,
            CompetitorsDataSource = competitorsDataSource,
            OportunidadPuntaje = oportunidadPuntaje,
            OportunidadConfianza = oportunidadConfianza,
            OportunidadExplanation = oportunidadExplanation,
            ScoreAdjustments = scoreAdjustments
        };
    }

    // Shown to the nearest few named competitors, not the raw DENUE count alone — a visitor
    // deciding whether to pursue this lot can act on "Farmacias Guadalajara, 650 m" in a way they
    // can't act on "2 competitors".
    private const int MaxNamedCompetitors = 3;

    private static string CongestionLabel(TrafficCongestionLevel level) => level switch
    {
        TrafficCongestionLevel.Low => "bajo",
        TrafficCongestionLevel.Moderate => "moderado",
        TrafficCongestionLevel.High => "alto",
        _ => "desconocido"
    };

    private static string VialidadLabel(VialidadType vialidad) => vialidad switch
    {
        VialidadType.AvenidaPrincipal => "avenida principal",
        VialidadType.CalleSecundaria => "calle secundaria",
        VialidadType.Privada => "calle privada",
        _ => "vialidad"
    };
}

// One instance per AnalyzeAsync call, shared by every criterion's ScoreBusinessAsync — see
// ViabilityAnalysisService.MaxPlacesCallsPerAnalysis for why. Not thread-safe by design: the
// competitor prefetch loop and the scoring loop that share one instance both await each call in
// sequence, never in parallel.
public sealed class PlacesCallBudget(int maxCalls)
{
    private int _remaining = maxCalls;

    public bool TryConsume()
    {
        if (_remaining <= 0) return false;
        _remaining--;
        return true;
    }
}
