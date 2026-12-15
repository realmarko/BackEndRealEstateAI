using NetTopologySuite.Geometries;

namespace RealEstate.Api.Models.Entities;

// Lakes/reservoirs/wetlands/riverbanks (OpenStreetMap, via Geofabrik's free Shapefile export of
// Mexico — see database/data-imports/osm-water-railways/). Same reasoning as WaterFeature's own
// doc comment; kept as a separate entity/table (not merged into WaterFeature) because OSM models
// these as polygons, not lines — a lake has an area to check ST_DWithin/ST_Intersects against,
// not a line to measure distance along.
//
// Not yet read by any service — only the import exists so far.
public class WaterBody
{
    // OpenStreetMap's own way/relation id — see WaterFeature.OsmId's own comment for why this is
    // the primary key instead of an auto-increment one.
    public long OsmId { get; set; }

    public string? Name { get; set; }

    // water | reservoir | riverbank | wetland* | glacier | dock — OSM's own `fclass`.
    public string Fclass { get; set; } = string.Empty;

    // SRID 4326 (WGS84) Polygon/MultiPolygon.
    public Geometry Boundary { get; set; } = null!;
}
