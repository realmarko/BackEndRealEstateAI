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

    // Informational only — see OportunidadDto.OfertaEnPoligono's own comment. Never feeds
    // Puntaje/Confianza/Huff; stored purely so the recomputed Explanation text can mention both
    // numbers without having to recompute the polygon filter on read.
    public int? OfertaEnPoligono { get; set; }

    // Informational only — how many of OfertaVecindad's own competitors are this giro's own chain
    // (see BusinessTypeCriteria.OwnBrandNames), not real competition. Never feeds Puntaje/Confianza/
    // Huff, same reasoning as OfertaEnPoligono above. Null when the giro isn't tied to one specific
    // brand (most of the catalog).
    public int? SameBrandNearby { get; set; }

    // "google_places" when DENUE had nothing registered and the Places fallback is what actually
    // found OfertaVecindad (see OportunidadSignalCalculator.FetchCompetitorsAsync) — null when
    // DENUE itself answered (even with a real 0). Same reasoning as
    // BusinessViabilityDto.CompetitorsDataSource: never let a Places-sourced count be mistaken for
    // an official INEGI registration.
    public string? OfertaDataSource { get; set; }

    // Independent of GiroKey (vialidad doesn't depend on the business type) but stored per row
    // anyway — denormalized so a reader of this table never needs a second join, and the extra
    // storage is trivial (a few thousand rows x a double).
    public double? VialidadScore { get; set; }
    public string? VialidadExplanation { get; set; }

    public DateTime ComputedAt { get; set; }

    // Which recompute run (see OportunidadRecomputeRun) wrote this row — lets a resumed run tell
    // "already done in THIS run" apart from a stale row an interrupted earlier run left behind, and
    // lets the final ranking pass select exactly the rows this run touched. Null for any row
    // written before this column existed; treated the same as "a different/older run" by the
    // cleanup step, same reasoning as every other nullable signal in this feature.
    public Guid? RecomputeRunId { get; set; }
}
