namespace RealEstate.Api.Models.Entities;

// Precalculated per-(AGEB, giro) demand signal, region-wide — fills the gap OportunidadService's
// own comment flags: a region-wide percentile needs every AGEB's HuffCapturedDemand ranked
// together, which a live per-viewport request can't do (it only ever sees the handful of AGEBs
// currently on screen). Written by OportunidadRecomputeService, triggered manually via
// GeomarketingController's admin-only recompute endpoint — not a scheduled job (see that
// endpoint's own comment for why).
public class OportunidadScore
{
    public string Cvegeo { get; set; } = string.Empty;
    public string GiroKey { get; set; } = string.Empty;

    // Huff (1964) gravity-model estimate of how many nearby people would pick a NEW store at this
    // AGEB over the real competitors (see OportunidadSignalCalculator.ComputeHuffCapturedDemand) —
    // distance-weighted, not a flat per-competitor split. Null means this AGEB had no neighbor
    // population to rank with at all when last computed — distinct from a genuine low value, same
    // reasoning as every other nullable signal in this feature (see OportunidadDto's own comments).
    public double? HuffCapturedDemand { get; set; }

    // Percentile of HuffCapturedDemand among every AGEB computed in the same run for this GiroKey —
    // region-wide (today: wherever AgebPopulation has coverage), not viewport-scoped like
    // OportunidadService.AnalyzeAsync's own live fallback.
    public double? DemandaPercentil { get; set; }

    public int? PoblacionVecindad { get; set; }
    public int NeighborCount { get; set; }
    public int? OfertaVecindad { get; set; }

    // Independent of GiroKey (vialidad doesn't depend on the business type) but stored per row
    // anyway — denormalized so a reader of this table never needs a second join, and the extra
    // storage is trivial (a few thousand rows x a double).
    public double? VialidadScore { get; set; }
    public string? VialidadExplanation { get; set; }

    public DateTime ComputedAt { get; set; }
}
