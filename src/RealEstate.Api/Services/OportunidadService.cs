using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public interface IOportunidadService
{
    // One OportunidadDto per AGEB in agebsInView (same order), each "habitantes por tienda de
    // giro cercana" — no Boundary set here, same as IAppreciationPotentialService.ScoreAgebAsync:
    // the caller already has the AgebPopulation and fills Boundary itself.
    Task<List<OportunidadDto>> AnalyzeAsync(List<AgebPopulation> agebsInView, BusinessTypeCriteria giro, CancellationToken cancellationToken = default);
}

// "Mapa de oportunidad" v1 — see the approved plan this was built from. Deliberately NOT the
// spec's H3-cell + precomputed-table design: reuses the AgebPopulation cells and DenueService's
// own 24h cache that GetCompetitorDensity/GetAppreciationPotential already rely on, computing a
// score live per viewport instead of via a scheduled ETL.
public class OportunidadService : IOportunidadService
{
    // Same "a few city blocks" neighborhood radius AppreciationPotentialService.NeighborAgebRadiusMeters
    // documents, but wider — a shopper's walk/drive to the nearest convenience-format store
    // reaches further than "is this AGEB about to converge with its immediate neighbor". Also
    // reused as the vialidad/acceso signal's own search radius below — "is this AGEB well
    // connected" is asked over the same neighborhood the demand/oferta signals already cover.
    private const double NeighborhoodRadiusMeters = 1000;

    // Vialidad/acceso weight in the final Puntaje (sección 2.2 del spec original — see this
    // plan's "Fuera de alcance" note on why it wasn't in Fase 1). The other 75% is the existing
    // within-viewport habPorTienda percentile — demand still carries most of the score, vialidad
    // tips it toward or away from zones that are (or aren't) realistically reachable.
    private const double VialidadWeight = 0.25;

    // Same timeout AppreciationPotentialService.ConnectivitySignalTimeout uses, same reasoning:
    // Overpass's free mirrors are occasionally all slow or down at once.
    private static readonly TimeSpan ConnectivitySignalTimeout = TimeSpan.FromSeconds(8);

    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly IDenueService _denueService;
    private readonly IRoadNetworkService _roadNetworkService;
    private readonly ILogger<OportunidadService> _logger;

    public OportunidadService(
        IDbContextFactory<ApplicationDbContext> dbContextFactory,
        IDenueService denueService,
        IRoadNetworkService roadNetworkService,
        ILogger<OportunidadService> logger)
    {
        _dbContextFactory = dbContextFactory;
        _denueService = denueService;
        _roadNetworkService = roadNetworkService;
        _logger = logger;
    }

    // VialidadScore null means the Overpass check failed/timed out for this AGEB — excluded from
    // Puntaje (falls back to the demand percentile alone), not scored as 0 (espacial-design-rules
    // #1's "no filler value" reasoning applies here too: a real "no vialidad" 0 and "couldn't
    // check" null must stay distinguishable).
    private record RawSignal(string Cvegeo, int? PoblacionVecindad, int NeighborCount, int? OfertaVecindad, double? VialidadScore, string? VialidadExplanation);

    public async Task<List<OportunidadDto>> AnalyzeAsync(List<AgebPopulation> agebsInView, BusinessTypeCriteria giro, CancellationToken cancellationToken = default)
    {
        var rawTasks = agebsInView.Select(a => ComputeRawAsync(a, giro, cancellationToken));
        var raw = await Task.WhenAll(rawTasks);

        // Percentil DENTRO del viewport visible, no city-wide — una tabla precalculada (fuera de
        // alcance de v1, ver el plan) haría falta para comparar contra TODOS los AGEB de la
        // cobertura. Más habitantes por tienda cercana = más oportunidad, así que se ordena
        // ascendente por habPorTienda y el percentil crece con el ranking.
        var ranked = raw
            .Select(r => new { r.Cvegeo, HabPorTienda = r.PoblacionVecindad is { } pop ? (double?)(pop / (double)((r.OfertaVecindad ?? 0) + 1)) : null })
            .Where(r => r.HabPorTienda is not null)
            .OrderBy(r => r.HabPorTienda)
            .ToList();

        var rankedCount = ranked.Count;
        var demandPercentileByCvegeo = new Dictionary<string, double>();
        for (var i = 0; i < rankedCount; i++)
        {
            demandPercentileByCvegeo[ranked[i].Cvegeo] = rankedCount > 1 ? Math.Round(i / (double)(rankedCount - 1) * 100, 1) : 50.0;
        }

        return raw.Select(r => ToDto(r, demandPercentileByCvegeo)).ToList();
    }

    private OportunidadDto ToDto(RawSignal r, Dictionary<string, double> demandPercentileByCvegeo)
    {
        var demandPercentile = demandPercentileByCvegeo.TryGetValue(r.Cvegeo, out var p) ? p : (double?)null;

        // Blends in vialidad only when both signals have real data — a demand-only AGEB (no
        // neighbor population to rank with) has no base to blend onto, and a vialidad-less one
        // just keeps the pure demand percentile instead of silently treating "couldn't check" as
        // "no vialidad" (which would unfairly drag its score toward 0).
        double? puntaje = (demandPercentile, r.VialidadScore) switch
        {
            (null, _) => null,
            (var d, null) => d,
            (var d, var v) => Math.Round(d!.Value * (1 - VialidadWeight) + v!.Value * VialidadWeight, 1)
        };

        // Confianza combina cuántos AGEB vecinos aportaron población (más vecinos = estimación de
        // poblacionVecindad menos sensible a un solo AGEB atípico), si la búsqueda DENUE de oferta
        // funcionó para este AGEB — un 0 real de competidores pesa igual que encontrar varios; solo
        // un OfertaVecindad nulo (falla de la llamada) resta confianza — y, más suave (0.8 en vez
        // de 0.5: vialidad es 25% de Puntaje, no la mitad del cálculo como oferta), si la señal de
        // vialidad también se pudo calcular — de lo contrario Puntaje ya cayó de vuelta al
        // percentil de demanda solo, y confianza debe reflejar que ese 25% quedó sin verificar.
        double? confianza = r.PoblacionVecindad is null
            ? null
            : Math.Round(Math.Clamp(r.NeighborCount / 3.0, 0, 1) * (r.OfertaVecindad is null ? 0.5 : 1.0) * (r.VialidadScore is null ? 0.8 : 1.0) * 100, 0);

        var baseExplanation = r switch
        {
            { PoblacionVecindad: null } => "Sin AGEB vecinos con población registrada en este radio.",
            { OfertaVecindad: null } => $"Población de vecindad: {r.PoblacionVecindad:N0} hab. en {NeighborhoodRadiusMeters:N0} m. No se pudo consultar la oferta cercana (DENUE).",
            _ => $"Población de vecindad: {r.PoblacionVecindad:N0} hab., {r.OfertaVecindad:N0} tiendas de este giro en {NeighborhoodRadiusMeters:N0} m."
        };
        var explanation = r.VialidadExplanation is { } vialidadExplanation ? $"{baseExplanation} {vialidadExplanation}" : baseExplanation;

        return new OportunidadDto
        {
            Cvegeo = r.Cvegeo,
            Puntaje = puntaje,
            DemandaPercentil = demandPercentile,
            Confianza = confianza,
            PoblacionVecindad = r.PoblacionVecindad,
            OfertaVecindad = r.OfertaVecindad,
            VialidadScore = r.VialidadScore,
            Explanation = explanation
        };
    }

    private async Task<RawSignal> ComputeRawAsync(AgebPopulation ageb, BusinessTypeCriteria giro, CancellationToken cancellationToken)
    {
        var centroid = ageb.Boundary.Centroid;
        var lat = centroid.Y;
        var lng = centroid.X;

        // All three independent of each other — run concurrently (not one-after-another) so one
        // AGEB's total wait is the SLOWEST of the three, not their sum. Adding the vialidad check
        // as a third sequential await here would have meant up to ~8s extra per AGEB whenever
        // Overpass is slow, on top of the DB + DENUE calls this already made.
        var poblacionTask = ComputePoblacionVecindadAsync(ageb, lat, lng, cancellationToken);
        var ofertaTask = ComputeOfertaVecindadAsync(ageb.Cvegeo, giro, lat, lng, cancellationToken);
        var vialidadTask = ComputeVialidadSignalAsync(ageb.Cvegeo, lat, lng, cancellationToken);
        await Task.WhenAll(poblacionTask, ofertaTask, vialidadTask);

        var (poblacionVecindad, neighborCount) = poblacionTask.Result;
        var ofertaVecindad = ofertaTask.Result;
        var (vialidadScore, vialidadExplanation) = vialidadTask.Result;

        return new RawSignal(ageb.Cvegeo, poblacionVecindad, neighborCount, ofertaVecindad, vialidadScore, vialidadExplanation);
    }

    private async Task<(int? PoblacionVecindad, int NeighborCount)> ComputePoblacionVecindadAsync(AgebPopulation ageb, double lat, double lng, CancellationToken cancellationToken)
    {
        try
        {
            // One short-lived context per AGEB (see IDbContextFactory above) — ComputeRawAsync now
            // runs this concurrently with the oferta/vialidad lookups below, and a single DbContext
            // instance can't serve concurrent operations even within one AGEB's own computation.
            // excludeCvegeo: null — this is "population within radius of this point", so the
            // AGEB's own population (distance 0 to its own centroid) should count, unlike
            // AppreciationPotentialService's self-excluding convergence signal.
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            var neighbors = await AgebNeighborhood.FindNearbyAsync(db, lat, lng, NeighborhoodRadiusMeters, excludeCvegeo: null, cancellationToken);
            return (neighbors.Sum(n => n.Population), neighbors.Count);
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: neighborhood population lookup failed for AGEB {Cvegeo}", ageb.Cvegeo);
            return (null, 0);
        }
    }

    private async Task<int?> ComputeOfertaVecindadAsync(string cvegeo, BusinessTypeCriteria giro, double lat, double lng, CancellationToken cancellationToken)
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

    // Weight 25% of Puntaje (see VialidadWeight above): real vialidad principal/transporte
    // público nearby, not DENUE or Google — same OSM/Overpass source and same 100/50/0 scoring
    // AppreciationPotentialService.AddConnectivitySignalAsync already uses for its own
    // conectividad signal, so "well connected" means the same thing in both features.
    private async Task<(double? Score, string? Explanation)> ComputeVialidadSignalAsync(string cvegeo, double lat, double lng, CancellationToken cancellationToken)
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
