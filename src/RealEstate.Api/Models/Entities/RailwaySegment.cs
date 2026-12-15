using NetTopologySuite.Geometries;

namespace RealEstate.Api.Models.Entities;

// Railway track (OpenStreetMap, via Geofabrik's free Shapefile export of Mexico — see
// database/data-imports/osm-water-railways/) — the geometry behind the derecho-de-vía buffer
// check planned for ViabilityAnalysisService (docs/gemini-code-1797282605652.md). Same reasoning
// as WaterFeature's own doc comment.
//
// The import itself already excludes urban transit (subway/monorail/tram/funicular/
// miniature_railway) — Fclass here is only ever rail, light_rail or narrow_gauge (see
// database/data-imports/osm-water-railways/convert.js and its own README for why).
//
// Not yet read by any service — only the import exists so far.
public class RailwaySegment
{
    // OpenStreetMap's own way id — see WaterFeature.OsmId's own comment for why this is the
    // primary key instead of an auto-increment one.
    public long OsmId { get; set; }

    public string? Name { get; set; }

    public string Fclass { get; set; } = string.Empty;

    // SRID 4326 (WGS84) LineString/MultiLineString.
    public Geometry Path { get; set; } = null!;
}
