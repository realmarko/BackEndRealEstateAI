using NetTopologySuite.Geometries;

namespace RealEstate.Api.Models.Entities;

// Rivers/canals/streams/drains (OpenStreetMap, via Geofabrik's free Shapefile export of Mexico —
// see database/data-imports/osm-water-railways/) — the geometry behind the CONAGUA zona-federal
// buffer check planned for ViabilityAnalysisService (docs/gemini-code-1797282605652.md). Same
// "static reference data, imported once, not queried live" shape as RoadNetworkSegment, and for
// the same reason: Overpass (OpenStreetMap's live query API) proved unreliable for this project
// (confirmed again, independently, while building this import — see that folder's own README).
//
// Not yet read by any service — only the import exists so far.
public class WaterFeature
{
    // OpenStreetMap's own node/way id — stable across re-imports (unlike an auto-increment Id,
    // which would renumber on every re-run), and the natural key the import's own
    // ON CONFLICT (osm_id) upsert already relies on.
    public long OsmId { get; set; }

    // Null for the many unnamed streams/drains OSM itself has no name for.
    public string? Name { get; set; }

    // river | canal | stream | drain — OSM's own `fclass`, kept as free text rather than an enum
    // since CONAGUA's buffer distance depends on it (a canal and a stream aren't necessarily the
    // same setback) and the exact mapping from fclass to meters isn't decided yet.
    public string Fclass { get; set; } = string.Empty;

    // SRID 4326 (WGS84) LineString/MultiLineString — already WGS84 at the source (OSM), unlike
    // RoadNetworkSegment.Path's INEGI source, which needed reprojecting.
    public Geometry Path { get; set; } = null!;
}
