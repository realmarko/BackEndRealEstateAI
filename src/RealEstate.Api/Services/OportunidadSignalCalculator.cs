using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

// PoblacionVecindad/OfertaVecindad/HuffCapturedDemand all come out of the same neighbor-AGEB +
// DENUE-competitor lookup (see ComputeDemandSignalAsync), so they're returned together instead of
// through three separate calls that would each redo the same DB/DENUE round trip.
public record DemandSignal(int? PoblacionVecindad, int NeighborCount, int? OfertaVecindad, double? HuffCapturedDemand);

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

    // Classic retail-gravity-model default (Huff 1964's own applications, and most textbook
    // treatments, use 2 absent a locally-fitted value) — provisional like every other numeric
    // threshold in this codebase's BusinessTypeCriteria catalog: there's no local sales/footfall
    // data yet to calibrate against, so this is a defensible starting point, not a measured one.
    private const double HuffDistanceDecayExponent = 2.0;

    // Floor applied to every Huff distance (to the candidate site AND to each competitor) — without
    // it, a population point sitting almost exactly on top of the candidate site (its own AGEB
    // centroid, distance ~0) would get an attraction score approaching infinity and swamp the
    // whole calculation. 150 m is roughly half a city block: close enough to read as "right here"
    // without letting the formula divide by (near) zero.
    private const double HuffMinDistanceMeters = 150.0;

    // Same timeout AppreciationPotentialService.ConnectivitySignalTimeout uses, same reasoning:
    // Overpass's free mirrors are occasionally all slow or down at once.
    private static readonly TimeSpan ConnectivitySignalTimeout = TimeSpan.FromSeconds(8);

    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly IDenueService _denueService;
    private readonly IRoadNetworkService _roadNetworkService;
    private readonly ILogger<OportunidadSignalCalculator> _logger;

    public OportunidadSignalCalculator(
        IDbContextFactory<ApplicationDbContext> dbContextFactory,
        IDenueService denueService,
        IRoadNetworkService roadNetworkService,
        ILogger<OportunidadSignalCalculator> logger)
    {
        _dbContextFactory = dbContextFactory;
        _denueService = denueService;
        _roadNetworkService = roadNetworkService;
        _logger = logger;
    }

    public async Task<DemandSignal> ComputeDemandSignalAsync(string cvegeo, double lat, double lng, BusinessTypeCriteria giro, CancellationToken cancellationToken = default)
    {
        var neighborsTask = FetchNeighborsAsync(cvegeo, lat, lng, cancellationToken);
        var competitorsTask = FetchCompetitorsAsync(cvegeo, giro, lat, lng, cancellationToken);
        await Task.WhenAll(neighborsTask, competitorsTask);

        var neighbors = neighborsTask.Result;
        var competitors = competitorsTask.Result;

        int? poblacionVecindad = neighbors is null ? null : neighbors.Sum(n => n.Population);
        int neighborCount = neighbors?.Count ?? 0;
        int? ofertaVecindad = competitors?.Count;

        // Huff needs a population to distribute (neighbors) but, like Puntaje's own ?? 0 fallback
        // below, treats a failed DENUE lookup as "no known competition" rather than invalidating
        // the whole estimate — same simplification the pre-Huff habPorTienda ratio already made.
        double? huffCapturedDemand = neighbors is null ? null : ComputeHuffCapturedDemand(neighbors, competitors ?? new List<DenueEstablishment>());

        return new DemandSignal(poblacionVecindad, neighborCount, ofertaVecindad, huffCapturedDemand);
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

    private async Task<List<DenueEstablishment>?> FetchCompetitorsAsync(string cvegeo, BusinessTypeCriteria giro, double lat, double lng, CancellationToken cancellationToken)
    {
        try
        {
            // ListNearbyAsync, not CountNearbyAsync — the Huff split needs each competitor's own
            // coordinates, not just how many there are. Same cache entry either way (CountNearbyAsync
            // is implemented as this call's .Count), so this isn't a second DENUE round trip.
            return await _denueService.ListNearbyAsync(giro.DenueSearchTerm, lat, lng, (int)NeighborhoodRadiusMeters, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: DENUE oferta lookup failed for AGEB {Cvegeo}, giro {Giro}", cvegeo, giro.Key);
            return null;
        }
    }

    // Huff (1964) gravity model, simplified to equal "attractiveness" for every store (this app has
    // no reliable store-size/sales data per DENUE establishment to weight by, so every store —
    // the hypothetical new one and every real competitor — pulls demand purely by distance).
    // For each nearby AGEB (treated as a population point at its own centroid), splits its
    // population between the candidate site and every real competitor in proportion to
    // 1/distance^HuffDistanceDecayExponent, then sums the share the candidate site would capture
    // across every population point — a single number of "people" instead of a raw competitor
    // count, because it accounts for HOW CLOSE each competitor actually is, not just whether one
    // exists somewhere in the same 1,000 m radius.
    private static double ComputeHuffCapturedDemand(List<NearbyAgeb> neighbors, List<DenueEstablishment> competitors)
    {
        double captured = 0;

        foreach (var neighbor in neighbors)
        {
            var newSiteAttraction = 1.0 / Math.Pow(Math.Max(neighbor.DistanceMeters, HuffMinDistanceMeters), HuffDistanceDecayExponent);
            var totalAttraction = newSiteAttraction;

            foreach (var competitor in competitors)
            {
                var distance = Math.Max(GeoFactory.DistanceMeters(neighbor.Lat, neighbor.Lng, competitor.Lat, competitor.Lng), HuffMinDistanceMeters);
                totalAttraction += 1.0 / Math.Pow(distance, HuffDistanceDecayExponent);
            }

            var probabilityChoosesNewSite = newSiteAttraction / totalAttraction;
            captured += neighbor.Population * probabilityChoosesNewSite;
        }

        return Math.Round(captured, 1);
    }

    // Weight 25% of Puntaje (see OportunidadScoring.VialidadWeight): real vialidad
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
