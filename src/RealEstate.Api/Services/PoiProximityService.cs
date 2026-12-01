using Microsoft.Extensions.Logging;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;

namespace RealEstate.Api.Services;

public interface IPoiProximityService
{
    // Runs every category in PoiProximityService.Categorias against DENUE for the given point —
    // shared by LeadsController's GET /{id}/poi-proximity and ViabilityAnalysisService.AnalyzeAsync
    // (the "Generadores de tráfico" section this replaced, 2026-12-01 — same categories, unified
    // into one 500 m/1000 m count table instead of two differently-shaped features reading the
    // same DENUE data).
    Task<List<PoiCategoryResultDto>> AnalizarAsync(double lat, double lng, CancellationToken cancellationToken = default);
}

public class PoiProximityService : IPoiProximityService
{
    // The widest radius either caller cares about — fetched once per category, then the 500 m
    // count is a plain filter over the same list, so this never costs two DENUE calls (and two
    // cache entries) per category.
    private const int RadiusMeters = 1000;

    // Named examples kept per category (nearest first) — matches the old TrafficGenerators
    // feature's own MaxTrafficGeneratorsPerCategory cap, so the viability-report map plots the
    // same number of markers per category as before.
    public const int MaxEjemplos = 2;

    // The "ancla" categories a convenience-store/supermarket site-selection team checks around a
    // candidate terreno, mapped to DENUE "Buscar" search terms (see DenueService.ListNearbyAsync).
    // Not tied to any one cadena: Oxxo, Neto, 3B, Aurrera, Chedraui and Walmart all read the same
    // anchors, just weigh them differently — this report is informational (raw counts/examples),
    // not a pass/fail the way EvaluacionCadenasService is. Superset of the old
    // ViabilityAnalysisService.TrafficGeneratorSearches catalog (adds centralAbasto; keeps
    // centroComercial/gasolinera for parity with what that feature used to show).
    private static readonly (string Key, string DisplayName, string DenueSearchTerm)[] Categorias =
    [
        ("mercado", "Mercados", "mercado"),
        ("centralAbasto", "Centrales y zonas de abasto", "central de abasto"),
        ("iglesia", "Iglesias", "iglesia"),
        ("escuela", "Escuelas", "escuela"),
        ("hospital", "Hospitales y clínicas", "hospital"),
        ("centroComercial", "Centros comerciales", "centro comercial"),
        ("gasolinera", "Gasolineras", "gasolinera"),
        ("panaderia", "Panaderías", "panadería"),
        ("carniceria", "Carnicerías", "carnicería"),
        ("verduleria", "Fruterías y verdulerías", "frutas y verduras"),
        ("tortilleria", "Tortillerías", "tortillería"),
        ("estetica", "Estéticas y salones de belleza", "salón de belleza")
    ];

    private readonly IDenueService _denueService;
    private readonly ILogger<PoiProximityService> _logger;

    public PoiProximityService(IDenueService denueService, ILogger<PoiProximityService> logger)
    {
        _denueService = denueService;
        _logger = logger;
    }

    public async Task<List<PoiCategoryResultDto>> AnalizarAsync(double lat, double lng, CancellationToken cancellationToken = default)
    {
        var tasks = Categorias.Select(categoria => AnalizarCategoriaAsync(categoria, lat, lng, cancellationToken));
        var results = await Task.WhenAll(tasks);
        return results.ToList();
    }

    private async Task<PoiCategoryResultDto> AnalizarCategoriaAsync(
        (string Key, string DisplayName, string DenueSearchTerm) categoria,
        double lat,
        double lng,
        CancellationToken cancellationToken)
    {
        // Each category is its own isolated DENUE call (see DenueService's own comment on when it
        // throws — a bad token, a malformed response, a timeout) — one category failing must not
        // take the other eleven down with it via Task.WhenAll's fail-fast behavior, same reasoning
        // as the old ViabilityAnalysisService.FindTrafficGeneratorsAsync's own per-search try/catch.
        List<DenueEstablishment> establishments;
        try
        {
            establishments = await _denueService.ListNearbyAsync(categoria.DenueSearchTerm, lat, lng, RadiusMeters, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "POI proximity lookup failed for category {Category}", categoria.Key);
            return new PoiCategoryResultDto { Key = categoria.Key, DisplayName = categoria.DisplayName, Disponible = false };
        }

        var byDistance = establishments
            .Select(e => new NearbyBusinessDto
            {
                Name = e.Name,
                DistanceMeters = (int)Math.Round(GeoFactory.DistanceMeters(lat, lng, e.Lat, e.Lng)),
                Lat = e.Lat,
                Lng = e.Lng
            })
            .OrderBy(e => e.DistanceMeters)
            .ToList();

        return new PoiCategoryResultDto
        {
            Key = categoria.Key,
            DisplayName = categoria.DisplayName,
            Count500m = byDistance.Count(e => e.DistanceMeters <= 500),
            Count1000m = byDistance.Count,
            Ejemplos = byDistance.Take(MaxEjemplos).ToList()
        };
    }
}
