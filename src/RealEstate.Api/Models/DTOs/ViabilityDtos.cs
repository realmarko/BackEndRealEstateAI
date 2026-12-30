namespace RealEstate.Api.Models.DTOs;

public class BusinessTypeCriteriaDto
{
    public bool UsesGooglePlaces { get; set; }
    public int? SaturationGoodMax { get; set; }
    public int? SaturationModerateMax { get; set; }
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public double MinFrontageMeters { get; set; }
    public double MinLotSizeSqm { get; set; }
    public double? MaxLotSizeSqm { get; set; }
    public bool? PrefersCornerLot { get; set; }
    public bool PrefersPrimaryRoadAccess { get; set; }
    public bool RequiresPavedStreetAccess { get; set; }
    public bool RequiresThroughTraffic { get; set; }
    public bool? PrefersHighTraffic { get; set; }
    public double? PopulationRadiusKm { get; set; }
    public int? MinPopulationInRadius { get; set; }
    public int? CompetitorExclusionRadiusMeters { get; set; }
    public double? MinCusRatio { get; set; }
    public bool BenefitsFromNearbyResidentialGrowth { get; set; }
    public string AcceptableLandUseCategories { get; set; } = string.Empty;
    public double? MinBuildingHeightMeters { get; set; }
    public int? MinParkingSpaces { get; set; }
    public bool? RequiresRegularShape { get; set; }
    public string? AnchorCategoryKeys { get; set; }
    public int? MinAnchorsNearby { get; set; }
    public double? HuffDistanceDecayExponentOverride { get; set; }
    public string? OwnBrandNames { get; set; }
    public string Notes { get; set; } = string.Empty;
}

// Deliberately excludes Key/DenueSearchTerm/GooglePlacesType — those wire the row to its
// DENUE/Places lookup, so changing them would break the competitor search; only DisplayName
// (purely cosmetic — the viability report's visible label) plus the numeric thresholds and
// Notes are meant to be tuned at runtime (see BusinessTypeCriteria's own doc comment).
public class BusinessTypeCriteriaUpdateDto
{
    // Null keeps the stored value, so a client that doesn't know this field can't switch it off.
    public bool? UsesGooglePlaces { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0, 1000)]
    public int? SaturationGoodMax { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0, 1000)]
    public int? SaturationModerateMax { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public double MinFrontageMeters { get; set; }
    public double MinLotSizeSqm { get; set; }
    public double? MaxLotSizeSqm { get; set; }
    public bool? PrefersCornerLot { get; set; }
    public bool PrefersPrimaryRoadAccess { get; set; }
    public bool RequiresPavedStreetAccess { get; set; }
    // Null keeps the stored value, like UsesGooglePlaces.
    public bool? RequiresThroughTraffic { get; set; }
    public bool? PrefersHighTraffic { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0.1, 10)]
    public double? PopulationRadiusKm { get; set; }
    public int? MinPopulationInRadius { get; set; }
    // Same ceiling as the map's own count endpoints.
    [System.ComponentModel.DataAnnotations.Range(1, 5000)]
    public int? CompetitorExclusionRadiusMeters { get; set; }
    public double? MinCusRatio { get; set; }
    public bool BenefitsFromNearbyResidentialGrowth { get; set; }
    public string AcceptableLandUseCategories { get; set; } = string.Empty;
    public double? MinBuildingHeightMeters { get; set; }
    public int? MinParkingSpaces { get; set; }
    public bool? RequiresRegularShape { get; set; }
    public string? AnchorCategoryKeys { get; set; }
    public int? MinAnchorsNearby { get; set; }
    public double? HuffDistanceDecayExponentOverride { get; set; }
    public string? OwnBrandNames { get; set; }
    public string Notes { get; set; } = string.Empty;
}

// One business type's fit for a given point/listing — the "why" behind the score, not just the
// number, so the frontend/PDF can explain each check instead of showing an opaque percentage.
public class BusinessViabilityDto
{
    public string Key { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    // A commercial chain's giro, shown first when the lot is fit for it (see ViabilityRanking).
    public bool IsChain { get; set; }
    // DENUE found no competitor and Google was not (successfully) asked, so the score may be
    // missing a disqualifier.
    public bool CompetitionUnverified { get; set; }
    // 0-100. See ViabilityAnalysisService for the weighting.
    public int Score { get; set; }
    // Set when either a hard-blocker check (flood risk, unresolved liens/debts) caps the score,
    // or the lot's known frontage/size falls below this business type's minimum and zeroes it
    // out entirely — explains the gap between "most checks passed" and a low/zero score, instead
    // of leaving it looking inconsistent with the passed/applicable ratio alone.
    public string? ScoreCapReason { get; set; }
    public List<ViabilityCheckDto> Checks { get; set; } = new();
    // Named establishments behind the "Competencia directa" check's count — nearest first,
    // capped (see ViabilityAnalysisService.MaxNamedCompetitors). Empty when the business type
    // isn't competitor-sensitive (no CompetitorExclusionRadiusMeters) or none were found.
    public List<NearbyBusinessDto> NearbyCompetitors { get; set; } = new();
    // Set to "google_places" when NearbyCompetitors came from the Places fallback (DENUE had
    // nothing registered for this giro/point — see ScoreBusinessAsync's own comment) rather than
    // DENUE itself; null when NearbyCompetitors is empty or DENUE answered it directly. Exists so
    // the frontend never mislabels a Google Maps-style result as "registro oficial de INEGI".
    public string? CompetitorsDataSource { get; set; }

    // "Mapa de oportunidad"'s region-wide Puntaje/Confianza/Explanation for this business type at
    // this point (see OportunidadScore) — null together when an admin hasn't run the recompute
    // for this giro yet (see GeomarketingController's own recompute endpoint), not when the data
    // genuinely scores low. Deliberately NOT computed live: a single point alone can't produce a
    // real percentile (that needs every AGEB in a region ranked together), so this only ever
    // shows the already-precomputed, region-wide number — the same one a visitor would see on the
    // map for this exact giro — rather than inventing a one-point approximation that isn't
    // comparable to anything.
    public double? OportunidadPuntaje { get; set; }
    public double? OportunidadConfianza { get; set; }
    public string? OportunidadExplanation { get; set; }

    // The graded (non pass/fail) adjustments behind the gap between the raw Checks pass ratio and
    // Score — co-tenancy synergy/canibalización (BusinessSynergyRule) and the same-giro direct
    // competitor penalty, all additive and applied before any hard-blocker cap. Shown to the
    // reader as a transparent "where did this number come from" legend, not just asserted.
    public List<ScoreAdjustmentDto> ScoreAdjustments { get; set; } = new();
}

public class ScoreAdjustmentDto
{
    public string Label { get; set; } = string.Empty;
    // Positive (synergy) or negative (canibalización/competencia directa) percentage points.
    public int Delta { get; set; }
}

// A named, real establishment near the point — either a same-category competitor
// (BusinessViabilityDto.NearbyCompetitors) or a traffic generator (ViabilityAnalysisDto.
// TrafficGenerators). Distance is straight-line (GeoFactory.DistanceMeters), not driving distance.
public class NearbyBusinessDto
{
    public string Name { get; set; } = string.Empty;
    public int DistanceMeters { get; set; }
    // So the frontend can plot a real marker on the viability-report map, not just list the
    // name/distance as text.
    public double Lat { get; set; }
    public double Lng { get; set; }
}

public class LatLngDto
{
    public double Lat { get; set; }
    public double Lng { get; set; }
}

public class NearbyRoadDto
{
    public string? Name { get; set; }
    public string Classification { get; set; } = string.Empty;
    public int DistanceMeters { get; set; }
    public double Lat { get; set; }
    public double Lng { get; set; }
    // The road's own shape near this point (OSM way geometry) — lets the frontend draw it
    // highlighted (a dashed line), not just mark a single point on it. Empty when OSM had no
    // geometry for this element (shouldn't happen for a way, but defend against it anyway).
    public List<LatLngDto> Geometry { get; set; } = new();
}

// Two independent reuses: ResidentialAnalysisDto.NearbyAmenities (its own "is this a good place
// to live" category search, unrelated to viability) and ViabilityAnalysisDto.NearbyTransit (public
// transit stops near the point, via Overpass — the one "traffic generator" that never fit the
// DENUE-category shape PoiCategoryResultDto now covers, so it kept its own named-list form instead
// of being folded into PoiProximity).
public class TrafficGeneratorDto
{
    public string Name { get; set; } = string.Empty;
    public int DistanceMeters { get; set; }
    // Human label for which search turned this up — e.g. "Parada de autobús"/"Central de
    // autobuses" for NearbyTransit (see ViabilityAnalysisService.FindTransitGeneratorsAsync), or
    // ResidentialAnalysisService's own amenity categories.
    public string Category { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lng { get; set; }
}

// An admin-captured announced infrastructure project (see InfrastructureProject) close enough to
// move the appeal of this point — a highway expansion or new industrial park is the kind of
// thing an investor weighs heavily but that has no other representation in this report.
public class NearbyInfrastructureProjectDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int DistanceMeters { get; set; }
    public DateTime AnnouncedDate { get; set; }
    public DateTime? ExpectedCompletionDate { get; set; }
    public string? SourceUrl { get; set; }
}

// The nearest SICT federal-highway traffic-count station (see TrafficCountStation /
// TrafficCountStationProximity) — real measured TDPA, shown as informational context only. Not a
// pass/fail criterion: there's no sourced per-business-type minimum TDPA, and inventing one would
// repeat the unverified-threshold mistake corrected across business_type_criteria 2026-11-04/05.
public class NearbyTrafficCountStationDto
{
    public string RouteName { get; set; } = string.Empty;
    public string? RouteKey { get; set; }
    public string State { get; set; } = string.Empty;
    public int Tdpa { get; set; }
    public string Period { get; set; } = string.Empty;
    public int DistanceMeters { get; set; }
}

// The nearest mapped river/canal/lake (WaterFeature/WaterBody — see WaterRailwayProximity).
// Distance alone is reported here for display; ViabilityAnalysisService.WaterZonaFederalMeters is
// what actually turns this into a hard blocker (Ley de Aguas Nacionales zona federal, 10 m).
public class NearbyWaterFeatureDto
{
    public string? Name { get; set; }
    public string Fclass { get; set; } = string.Empty;
    public int DistanceMeters { get; set; }
}

// The nearest mapped railway track (RailwaySegment — see WaterRailwayProximity), same
// informational-only reasoning as NearbyWaterFeatureDto above (derecho-de-vía buffer not decided
// yet).
public class NearbyRailwayDto
{
    public string? Name { get; set; }
    public string Fclass { get; set; } = string.Empty;
    public int DistanceMeters { get; set; }
}

// Low/Moderate/High bucketing of the delay ratio Google Routes API reports for the nearest
// major road (live "duration" vs. free-flow "staticDuration") — see GoogleTrafficService. This
// is a real-time snapshot, not an average-annual-daily-traffic (AADT) count: it tells you how
// congested the road is right now, not how many vehicles pass per day.
public enum TrafficCongestionLevel
{
    Low,
    Moderate,
    High
}

public class ViabilityCheckDto
{
    public string Label { get; set; } = string.Empty;
    // true = meets the criterion, false = fails it, null = the listing is missing the data
    // needed to evaluate this one — ViabilityAnalysisService.ScoreBusinessAsync counts that
    // against the score (a listing with little data filled in shouldn't score near 100% just
    // because the few checks it COULD run happened to pass).
    public bool? Passed { get; set; }
    public string Detail { get; set; } = string.Empty;
}

public class ViabilityReportRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
}

public class ViabilityAnalysisDto
{
    public double Lat { get; set; }
    public double Lng { get; set; }
    // Already discounted by CatchmentBarrierFraction when a river/canal/railway splits the AGEB
    // this is based on — see CatchmentBarrier's own comment. Not the raw census total.
    public int? PopulationInRadius { get; set; }
    // Set only when a mapped barrier actually cuts PopulationInRadius down from the AGEB's raw
    // total — e.g. 0.42 means only ~42% of the census block's population is on this point's side.
    // Null (not 1.0) when nothing crosses the AGEB, so the frontend can tell "no barrier" from
    // "barrier found but it didn't reduce anything."
    public double? CatchmentBarrierFraction { get; set; }
    public double? SocioeconomicScore { get; set; }
    public bool PopulationDataAvailable { get; set; }
    public List<BusinessViabilityDto> Businesses { get; set; } = new();
    // Giros left out of an anonymous visitor's teaser (see ViabilityTeaser); 0 for registered users.
    public int HiddenBusinesses { get; set; }
    // "Qué hay cerca" — the same 500 m/1000 m DENUE-category breakdown as Lead's own
    // GET /{id}/poi-proximity (PoiProximityService), shared across every business type unlike
    // NearbyCompetitors which is per-type. Replaced the old TrafficGenerators field (2026-12-01):
    // same DENUE categories, now one count table instead of a capped named list.
    public List<PoiCategoryResultDto> PoiProximity { get; set; } = new();
    // Public transit stops near the point (Overpass) — not DENUE-sourced, so it never fit
    // PoiProximity's category-count shape; kept as its own named list (see TrafficGeneratorDto).
    public List<TrafficGeneratorDto> NearbyTransit { get; set; } = new();
    // True when the Overpass transit lookup itself failed — an empty NearbyTransit otherwise reads
    // identically to "genuinely no transit stop nearby".
    public bool TransitDataUnavailable { get; set; }
    // Real mapped highways/avenues near the point (OpenStreetMap), not just the listing's own
    // self-reported PrimaryVialidadType — see ViabilityAnalysisService.FindNearbyRoadsAsync.
    public List<NearbyRoadDto> NearbyRoads { get; set; } = new();
    // Admin-captured announced projects (highway expansions, new industrial parks, etc.) within
    // reach of this point — see InfrastructureProjectProximity. Empty is a real "none nearby",
    // not a data-source failure (there's no external source to fail; it's admin-entered), so
    // there's no *DataUnavailable companion flag for this one.
    public List<NearbyInfrastructureProjectDto> NearbyInfrastructureProjects { get; set; } = new();
    // The nearest federal-highway TDPA reading within reach, or null when none is — like
    // NearbyInfrastructureProjects, a real "none nearby" (most listings aren't near a federal
    // highway counting station), not a data-source failure, so no *DataUnavailable companion flag.
    public NearbyTrafficCountStationDto? NearbyTrafficCountStation { get; set; }
    // True when the OSM/Overpass road lookup itself failed (both mirrors down/erroring) rather
    // than genuinely finding nothing — an empty NearbyRoads otherwise reads identically to "no
    // major roads nearby", which is what a 2026-10-18 Overpass outage was mistaken for a bug.
    public bool RoadsDataUnavailable { get; set; }
    // Real-time road-congestion snapshot from Google Routes API for the nearest major road found
    // above (NearbyRoads) — null when there's no nearby road with mapped geometry to measure, or
    // the lookup failed/is unconfigured (see TrafficDataUnavailable to tell those apart).
    public TrafficCongestionLevel? TrafficCongestionLevel { get; set; }
    public string? TrafficCongestionRoadName { get; set; }
    public bool TrafficDataUnavailable { get; set; }
    // Null is a real "none within DefaultSearchRadiusMeters" (same as NearbyInfrastructureProjects
    // above) — the water/railway import only covers Puebla/Tlaxcala/Querétaro today, so a point
    // genuinely outside that coverage also reads as null; there's no *DataUnavailable companion
    // flag for either since there's no external call to fail, just a local lookup.
    public NearbyWaterFeatureDto? NearestWaterFeature { get; set; }
    public NearbyRailwayDto? NearestRailway { get; set; }
    // Real drivable distance/duration to the best-reachable nearby major road (see NearbyRoads)
    // via Google Routes API — see ViabilityAnalysisService's own comment on RouteConnectivity for
    // why this is informational only for now (Phase 1, 2026-12-15), not yet scored. Null is either
    // no nearby road to measure against or the lookup failed — RouteConnectivityDataUnavailable
    // tells those apart, same pattern as RoadsDataUnavailable/TrafficDataUnavailable above.
    public RouteConnectivityDto? RouteConnectivity { get; set; }
    public bool RouteConnectivityDataUnavailable { get; set; }
}

public class RouteConnectivityDto
{
    public string? RoadName { get; set; }
    public int DistanceMeters { get; set; }
    public int DurationSeconds { get; set; }
    public int StraightLineMeters { get; set; }
    public double DetourRatio { get; set; }
}
