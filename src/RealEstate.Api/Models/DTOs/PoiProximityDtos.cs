namespace RealEstate.Api.Models.DTOs;

// Shared by Lead's GET /{id}/poi-proximity (admin captación panel) and ViabilityAnalysisDto's own
// PoiProximity field (the public "Reporte de Viabilidad Comercial", which this replaced — see
// PoiProximityService's own header comment) — one row per "ancla" category: how many
// DENUE-registered establishments of that kind sit within 500 m and within 1000 m of the point,
// plus up to PoiProximityService.MaxEjemplos named examples (with coordinates, so either caller
// can still plot map markers from this same response). These are the walk-in-traffic anchors a
// convenience-store/supermarket site-selection team looks for around a candidate terreno, not a
// hard pass/fail criterion the way CadenaCriterio is — just counts for a human to read directly.
public class PoiCategoryResultDto
{
    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int Count500m { get; set; }
    public int Count1000m { get; set; }
    // Nearest first, capped at PoiProximityService.MaxEjemplos — empty (not just a null "nearest")
    // when Count1000m is 0.
    public List<NearbyBusinessDto> Ejemplos { get; set; } = new();

    // False when this category's own DENUE search failed (timeout, rate limit, bad response) —
    // see PoiProximityService's own per-category try/catch. Counts are meaningless (left at 0)
    // when this is false: showing "0 mercados" for a category DENUE couldn't actually be asked
    // about would misreport a failed lookup as a confirmed absence.
    public bool Disponible { get; set; } = true;
}
