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
    // reaches further than "is this AGEB about to converge with its immediate neighbor".
    private const double NeighborhoodRadiusMeters = 1000;

    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly IDenueService _denueService;
    private readonly ILogger<OportunidadService> _logger;

    public OportunidadService(
        IDbContextFactory<ApplicationDbContext> dbContextFactory,
        IDenueService denueService,
        ILogger<OportunidadService> logger)
    {
        _dbContextFactory = dbContextFactory;
        _denueService = denueService;
        _logger = logger;
    }

    private record RawSignal(string Cvegeo, int? PoblacionVecindad, int NeighborCount, int? OfertaVecindad);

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
        var puntajeByCvegeo = new Dictionary<string, double>();
        for (var i = 0; i < rankedCount; i++)
        {
            puntajeByCvegeo[ranked[i].Cvegeo] = rankedCount > 1 ? Math.Round(i / (double)(rankedCount - 1) * 100, 1) : 50.0;
        }

        return raw.Select(r => ToDto(r, puntajeByCvegeo)).ToList();
    }

    private OportunidadDto ToDto(RawSignal r, Dictionary<string, double> puntajeByCvegeo)
    {
        var puntaje = puntajeByCvegeo.TryGetValue(r.Cvegeo, out var p) ? p : (double?)null;

        // Confianza combina cuántos AGEB vecinos aportaron población (más vecinos = estimación de
        // poblacionVecindad menos sensible a un solo AGEB atípico) y si la búsqueda DENUE de oferta
        // funcionó para este AGEB — un 0 real de competidores pesa igual que encontrar varios; solo
        // un OfertaVecindad nulo (falla de la llamada) resta confianza.
        double? confianza = r.PoblacionVecindad is null
            ? null
            : Math.Round(Math.Clamp(r.NeighborCount / 3.0, 0, 1) * (r.OfertaVecindad is null ? 0.5 : 1.0) * 100, 0);

        var explanation = r switch
        {
            { PoblacionVecindad: null } => "Sin AGEB vecinos con población registrada en este radio.",
            { OfertaVecindad: null } => $"Población de vecindad: {r.PoblacionVecindad:N0} hab. en {NeighborhoodRadiusMeters:N0} m. No se pudo consultar la oferta cercana (DENUE).",
            _ => $"Población de vecindad: {r.PoblacionVecindad:N0} hab., {r.OfertaVecindad:N0} tiendas de este giro en {NeighborhoodRadiusMeters:N0} m."
        };

        return new OportunidadDto
        {
            Cvegeo = r.Cvegeo,
            Puntaje = puntaje,
            Confianza = confianza,
            PoblacionVecindad = r.PoblacionVecindad,
            OfertaVecindad = r.OfertaVecindad,
            Explanation = explanation
        };
    }

    private async Task<RawSignal> ComputeRawAsync(AgebPopulation ageb, BusinessTypeCriteria giro, CancellationToken cancellationToken)
    {
        var centroid = ageb.Boundary.Centroid;
        var lat = centroid.Y;
        var lng = centroid.X;

        int? poblacionVecindad = null;
        var neighborCount = 0;
        try
        {
            // One short-lived context per AGEB (see IDbContextFactory above) — AnalyzeAsync runs
            // this in parallel across AGEBs (Task.WhenAll), and a single DbContext instance can't
            // serve concurrent operations. excludeCvegeo: null — this is "population within
            // radius of this point", so the AGEB's own population (distance 0 to its own centroid)
            // should count, unlike AppreciationPotentialService's self-excluding convergence signal.
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            var neighbors = await AgebNeighborhood.FindNearbyAsync(db, lat, lng, NeighborhoodRadiusMeters, excludeCvegeo: null, cancellationToken);
            poblacionVecindad = neighbors.Sum(n => n.Population);
            neighborCount = neighbors.Count;
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: neighborhood population lookup failed for AGEB {Cvegeo}", ageb.Cvegeo);
        }

        int? ofertaVecindad = null;
        try
        {
            ofertaVecindad = await _denueService.CountNearbyAsync(giro.DenueSearchTerm, lat, lng, (int)NeighborhoodRadiusMeters, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Oportunidad: DENUE oferta lookup failed for AGEB {Cvegeo}, giro {Giro}", ageb.Cvegeo, giro.Key);
        }

        return new RawSignal(ageb.Cvegeo, poblacionVecindad, neighborCount, ofertaVecindad);
    }
}
