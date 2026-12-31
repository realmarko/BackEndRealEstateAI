using System.Text.Json;

namespace RealEstate.Api.Models.DTOs;

public class BusinessDensityDto
{
    public int Count { get; set; }

    // How many of Count were added by hand (tiendas verificadas); only business-density sets it.
    public int VerifiedCount { get; set; }

    // places-count only: Google was not asked and nothing is stored, so Count says nothing.
    public bool NotAsked { get; set; }

    // The businesses behind Count, for drawing them on the map.
    public List<PoiPlaceDto> Places { get; set; } = new();
}

public class NearbySchoolDto
{
    public string Name { get; set; } = string.Empty;
    public string? Vicinity { get; set; }
    public double? Rating { get; set; }
    public double DistanceKm { get; set; }
}

// One marker for the map's POI checklist layer (schools/pharmacies/OXXO/etc.) — see
// GeomarketingController.PoiCategory.
public class PoiPlaceDto
{
    public string Name { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lng { get; set; }
}

public class MunicipalityListItemDto
{
    public string Cvegeo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string StateName { get; set; } = string.Empty;
}

public class StateListItemDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class MunicipalityBoundaryDto
{
    public string Cvegeo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    // A GeoJSON Geometry object (e.g. {"type":"Polygon","coordinates":[...]}) — typed as
    // JsonElement, not string, so System.Text.Json embeds it as real JSON on the way out instead
    // of double-escaping it as a quoted string.
    public JsonElement Boundary { get; set; }
}

public class AgebBoundaryDto
{
    public string Cvegeo { get; set; } = string.Empty;
    public JsonElement Boundary { get; set; }
    public string? EstimatedSocioeconomicLevel { get; set; }
}

public class AgebCompetitorDensityDto
{
    public string Cvegeo { get; set; } = string.Empty;
    public JsonElement Boundary { get; set; }
    // Count at this AGEB's centroid, not a true area aggregate (see GeomarketingController's
    // endpoint comment) — null means the DENUE lookup failed for this one AGEB, shown distinct
    // from a genuine 0.
    public int? CompetitorCount { get; set; }
}

public class AppreciationPotentialDto
{
    public string Cvegeo { get; set; } = string.Empty;
    public JsonElement Boundary { get; set; }

    // Null means no signal had enough data for this AGEB — distinct from a genuine low score of 0,
    // which would wrongly read as "bad potential" instead of "unknown".
    public double? Score { get; set; }

    // One human-readable line per signal that contributed to Score, so the number is never a
    // black box — mirrors ViabilityCheckDto.Detail's role in ViabilityAnalysisService.
    public List<string> Explanations { get; set; } = new();
}

public class OportunidadDto
{
    public string Cvegeo { get; set; } = string.Empty;
    public JsonElement Boundary { get; set; }

    // 75% within-viewport "habitantes por tienda" percentile (same v1 caveat as before — not a
    // city-wide percentile) blended with 25% VialidadScore below when both are available; falls
    // back to the demand percentile alone when VialidadScore is null (see OportunidadService's
    // own comment). Null when this AGEB had no neighbor population to rank with at all.
    public double? Puntaje { get; set; }

    // The 75%-weighted component of Puntaje on its own (pre-blend) — exposed so a caller can show
    // "demanda" and "vialidad" as separate bars/numbers instead of only the combined Puntaje. Now
    // ranked by HuffCapturedDemand (see its own comment), not a raw habitantes-por-tienda ratio.
    // Same nullability as Puntaje (both come from the same ranking).
    public double? DemandaPercentil { get; set; }

    // 0-100: how much to trust Puntaje for this AGEB — lower when few neighbor AGEBs contributed
    // population, or when the DENUE lookup for this AGEB's own oferta failed.
    public double? Confianza { get; set; }

    public int? PoblacionVecindad { get; set; }
    public int? OfertaVecindad { get; set; }

    // Informational only — how many of OfertaVecindad's own competitors fall inside the exact
    // neighborhood polygon (union of every neighbor AGEB's real boundary) rather than just within
    // the radius. Never feeds Puntaje/Confianza/Huff (see OportunidadSignalCalculator's own
    // comment) — shown alongside OfertaVecindad so a property at a polygon's edge can show both
    // "0 within this exact zone" and "3 within the broader radius" instead of one hiding the
    // other. Null under the same conditions OfertaVecindad is.
    public int? OfertaEnPoligono { get; set; }

    // "google_places" when DENUE had nothing registered and Google Places is what actually found
    // OfertaVecindad (a real business that exists but lags INEGI's own census) — null when DENUE
    // itself answered. Same reasoning as BusinessViabilityDto.CompetitorsDataSource.
    public string? OfertaDataSource { get; set; }

    // Huff (1964) gravity-model estimate of how many of the people in PoblacionVecindad would
    // realistically pick a NEW store at this AGEB over the real competitors OfertaVecindad only
    // counts — distance-weighted, not a flat per-competitor split (see
    // OportunidadSignalCalculator.ComputeHuffCapturedDemand). DemandaPercentil above is this value
    // ranked into a percentile; this is the raw number behind it, shown so the percentile is never
    // a black box. Null under the same conditions DemandaPercentil is.
    public double? HuffCapturedDemand { get; set; }

    // How many of OfertaVecindad's own competitors are actually this giro's own chain (see
    // BusinessTypeCriteria.OwnBrandNames) — cannibalization, not real competition. Null when the
    // giro isn't tied to one specific brand (most of the catalog) or the lookup failed. Never feeds
    // Puntaje/Confianza/Huff — informational only, same reasoning as OfertaEnPoligono.
    public int? SameBrandNearby { get; set; }

    // 0/50/100 — real vialidad principal and/or transporte público within the same neighborhood
    // radius (OSM/Overpass, same source and scoring as AppreciationPotentialService's own
    // conectividad signal). Null means the check failed/timed out, not "no vialidad" — excluded
    // from Puntaje rather than treated as a real 0 (see ToDto's own comment).
    public double? VialidadScore { get; set; }

    public string Explanation { get; set; } = string.Empty;
}

// One row of "modo prospección" — GeomarketingController.GetOportunidadProspeccion's ranked,
// filterable, paginated list over the same precomputed OportunidadScore data as OportunidadDto's
// region-wide branch and ExportOportunidad's CSV, just without a polygon (a list row never needs
// the full boundary — Lat/Lng is the AGEB's centroid, enough for a "ver en mapa" deep link).
public class OportunidadProspeccionRowDto
{
    public string Cvegeo { get; set; } = string.Empty;
    public string Municipio { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lng { get; set; }
    public double? Puntaje { get; set; }
    public double? Confianza { get; set; }
    public double? DemandaPercentil { get; set; }
    public double? VialidadScore { get; set; }
    public int? PoblacionVecindad { get; set; }
    public int? OfertaVecindad { get; set; }
    public int? OfertaEnPoligono { get; set; }
    public int? SameBrandNearby { get; set; }
    public double? HuffCapturedDemand { get; set; }
    public string Explanation { get; set; } = string.Empty;
}

// The tunable knobs behind Puntaje/Huff — see OportunidadSettings' own comments for what each one
// does. Read-only for anonymous visitors (GeomarketingController.GetOportunidadSettings, same
// "powers a live calculation, so it's not a secret" reasoning as BusinessTypeCriteriaController's
// own GET), admin-editable via the matching PUT.
public class OportunidadSettingsDto
{
    public double VialidadWeight { get; set; }
    public double HuffDistanceDecayExponent { get; set; }
    public double HuffMinDistanceMeters { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class OportunidadSettingsUpdateDto
{
    public double VialidadWeight { get; set; }
    public double HuffDistanceDecayExponent { get; set; }
    public double HuffMinDistanceMeters { get; set; }
}

// One row per giro that has at least one precomputed OportunidadScore — lets an admin see, per
// giro, whether/when the region-wide recompute last ran, without a separate in-memory tracker
// that could drift from what's actually in the table.
public class OportunidadRecomputeStatusDto
{
    public string GiroKey { get; set; } = string.Empty;
    public int AgebCount { get; set; }
    public DateTime LastComputedAt { get; set; }

    // From OportunidadRecomputeRun — null when this giro has never had a tracked run (only old
    // data from before this column existed, or truly never recomputed). RunInProgress true means
    // FinishedAt is still null: either genuinely running right now, or interrupted (a deploy/crash
    // killed it) and waiting for the next recompute call to resume it automatically — this endpoint
    // can't tell those two apart on its own, so check AgebsDone against AgebCount over a couple of
    // polls a few minutes apart to tell "still making progress" from "stuck, re-trigger it".
    public bool RunInProgress { get; set; }
    public int? AgebsDone { get; set; }
    public int? AgebsTotal { get; set; }
    public DateTime? RunStartedAt { get; set; }
}

// Single-point counterpart to AppreciationPotentialDto — same Score/Explanations, no
// Cvegeo/Boundary (the caller already knows which point it asked about, and a full AGEB polygon
// is wasted payload for a single-property lookup like the comparison page).
public class AppreciationPotentialAtPointDto
{
    public double? Score { get; set; }
    public List<string> Explanations { get; set; } = new();
}

// One OSM way segment for the "Vialidades principales y secundarias" map layer
// (GeomarketingController.GetRoads) — unlike NearbyRoadDto (ViabilityDtos.cs, a single property's
// nearest road), this has no DistanceMeters/reference point: a city has many same-named avenue
// segments across a whole viewport, and every one of them needs to be drawn, not just the closest.
public class RoadSegmentDto
{
    public string? Name { get; set; }
    public string Classification { get; set; } = string.Empty;
    public List<LatLngDto> Geometry { get; set; } = new();
}

public class PopulationDensityDto
{
    public int Population { get; set; }
    public double AreaSqKm { get; set; }
    public double DensityPerSqKm { get; set; }
    public int CensusYear { get; set; }

    // Socioeconomic proxy estimated from public INEGI Census indicators — NOT the commercial
    // AMAI NSE classification (see SocioeconomicLevel). Null for the AGEBs INEGI's own data
    // masking left with too few source indicators to estimate from.
    public double? SocioeconomicScore { get; set; }
    public string? EstimatedSocioeconomicLevel { get; set; }
}

// Request for AreaDemographics — the same freehand-drawn shape the CMA endpoint takes (see
// CmaRequestDto), reusing LatLngPointDto rather than duplicating an identical point type.
public class AreaDemographicsRequestDto
{
    public List<LatLngPointDto> Points { get; set; } = new();
}

public class AreaDemographicsDto
{
    // Sum of Population for every AGEB that at least touches the drawn shape (Intersects, not
    // Contains) — an AGEB straddling the shape's edge counts in full, so this reads as an upper
    // bound on the area actually drawn, not an exact figure. Null when no imported AGEB touches
    // the shape at all (outside Puebla/Tlaxcala/Querétaro coverage today) — distinct from a
    // genuine 0, which would wrongly read as "an empty area" instead of "no data here".
    public int? EstimatedPopulation { get; set; }
    // How many AGEBs EstimatedPopulation was summed from — shown alongside it so the "suma de
    // zonas censales que tocan el área" caveat has a concrete number, not just prose.
    public int AgebCount { get; set; }
    public int? CensusYear { get; set; }

    // INEGI DENUE's own total business count ("todos" — every registered economic unit, not one
    // category) within BusinessRadiusMeters of the drawn shape's centroid — NOT the whole drawn
    // shape (see GeomarketingController.AreaDemographicsBusinessRadiusMeters's own comment for
    // why "todos" can't reliably scale to an arbitrary area the way EstimatedPopulation does).
    // Null means the live DENUE lookup itself failed (distinct from a genuine 0).
    public int? BusinessCount { get; set; }
    public int BusinessRadiusMeters { get; set; }

    public double AreaSqKm { get; set; }
}
