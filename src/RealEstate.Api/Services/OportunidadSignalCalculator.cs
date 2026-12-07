using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public interface IOportunidadSignalCalculator
{
    Task<(int? PoblacionVecindad, int NeighborCount)> ComputePoblacionVecindadAsync(string cvegeo, double lat, double lng, CancellationToken cancellationToken = default);
    Task<int?> ComputeOfertaVecindadAsync(string cvegeo, BusinessTypeCriteria giro, double lat, double lng, CancellationToken cancellationToken = default);
    Task<(double? Score, string? Explanation)> ComputeVialidadSignalAsync(string cvegeo, double lat, double lng, CancellationToken cancellationToken = default);
}

// Per-AGEB raw signal lookups (población de vecindad, oferta DENUE, vialidad/acceso OSM) shared
// by OportunidadService (live, per-viewport) and OportunidadRecomputeService (region-wide
// precompute) — extracted out of OportunidadService (which originally owned these as private
// methods) so both callers pay for exactly one implementation of "ask DENUE/Overpass about this
// point", not two copies that could drift.
public class OportunidadSignalCalculator : IOportunidadSignalCalculator
{
    // Same "a few city blocks" neighborhood radius AppreciationPotentialService.NeighborAgebRadiusMeters
    // documents, but wider — a shopper's walk/drive to the nearest convenience-format store
    // reaches further than "is this AGEB about to converge with its immediate neighbor". Also
    // reused as the vialidad/acceso signal's own search radius below — "is this AGEB well
    // connected" is asked over the same neighborhood the demand/oferta signals already cover.
    public const double NeighborhoodRadiusMeters = 1000;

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

    public async Task<(int? PoblacionVecindad, int NeighborCount)> ComputePoblacionVecindadAsync(string cvegeo, double lat, double lng, CancellationToken cancellationToken = default)
    {
        try
        {
            // One short-lived context per call (IDbContextFactory) — callers run this concurrently
            // with the oferta/vialidad lookups, and a single DbContext instance can't serve
            // concurrent operations even within one AGEB's own computation.
            // excludeCvegeo: null — this is "population within radius of this point", so the
            // AGEB's own population (distance 0 to its own centroid) should count, unlike
            // AppreciationPotentialService's self-excluding convergence signal.
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            var neighbors = await AgebNeighborhood.FindNearbyAsync(db, lat, lng, NeighborhoodRadiusMeters, excludeCvegeo: null, cancellationToken);
            return (neighbors.Sum(n => n.Population), neighbors.Count);
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: neighborhood population lookup failed for AGEB {Cvegeo}", cvegeo);
            return (null, 0);
        }
    }

    public async Task<int?> ComputeOfertaVecindadAsync(string cvegeo, BusinessTypeCriteria giro, double lat, double lng, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _denueService.CountNearbyAsync(giro.DenueSearchTerm, lat, lng, (int)NeighborhoodRadiusMeters, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: DENUE oferta lookup failed for AGEB {Cvegeo}, giro {Giro}", cvegeo, giro.Key);
            return null;
        }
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
