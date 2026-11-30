using NetTopologySuite.Geometries;

namespace RealEstate.Api.Extensions;

// Every geometry the app builds server-side (AGEB lookup points, bbox queries) is WGS84 (SRID
// 4326) with the default precision model — one shared factory means that never has to be
// re-decided (or re-typo'd) per file.
public static class GeoFactory
{
    public static readonly GeometryFactory Instance = new(new PrecisionModel(), 4326);

    // Shared by every endpoint that takes a map-viewport bounding box (GeomarketingController's
    // AGEB search, ListingsController's listing search) — both need the same 5-point closed-ring
    // polygon in the same winding order, and both need the same swLat<neLat / swLng<neLng guard:
    // without it, inverted corners (e.g. a pan across the antimeridian) build a self-crossing
    // polygon that PostGIS/GEOS can throw on, turning what should be an empty result into an
    // unhandled 500 instead of the plain range filter's old graceful "zero rows".
    public static Polygon CreateBoundingBox(double swLat, double swLng, double neLat, double neLng)
    {
        if (swLat >= neLat) throw new ArgumentException("swLat must be less than neLat.");
        if (swLng >= neLng) throw new ArgumentException("swLng must be less than neLng.");

        return Instance.CreatePolygon(new[]
        {
            new Coordinate(swLng, swLat),
            new Coordinate(neLng, swLat),
            new Coordinate(neLng, neLat),
            new Coordinate(swLng, neLat),
            new Coordinate(swLng, swLat)
        });
    }

    // For an arbitrary freehand-drawn area (ListingsController's CMA endpoint) rather than a
    // rectangular viewport — same closed-ring requirement as CreateBoundingBox above (the ring's
    // first and last coordinates must match), auto-closed here since the frontend's drawn path
    // doesn't necessarily end back on its starting point.
    public static Polygon CreatePolygon(IReadOnlyList<(double Lat, double Lng)> points)
    {
        if (points.Count < 3) throw new ArgumentException("At least 3 points are required to define an area.");

        var coordinates = points.Select(p => new Coordinate(p.Lng, p.Lat)).ToList();
        if (coordinates[0] != coordinates[^1]) coordinates.Add(coordinates[0]);

        return Instance.CreatePolygon(coordinates.ToArray());
    }

    // Great-circle distance in meters — used where a straight-line "how far is it" number is
    // wanted for display (e.g. ViabilityAnalysisService's nearby-competitor list) rather than a
    // PostGIS geography query, since the inputs here are two plain lat/lng pairs already in
    // memory, not something worth round-tripping to the database for.
    private const double EarthRadiusMeters = 6_371_000;

    public static double DistanceMeters(double lat1, double lng1, double lat2, double lng2)
    {
        var dLat = DegreesToRadians(lat2 - lat1);
        var dLng = DegreesToRadians(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusMeters * c;
    }

    // Approximate lat/lng half-width of a radiusMeters-wide box centered at lat — the same
    // "111,000 m per degree of latitude, scaled by cos(lat) for longitude" approximation that was
    // independently copy-pasted in ViabilityAnalysisService.FindNearbyFraccionamientosAsync,
    // FraccionamientoIngestionService.FindMatchAsync, and (twice) AppreciationPotentialService —
    // centralized here so a future correction to the approximation (or a switch to a true PostGIS
    // radius query) only needs to happen in one place. Meant as a cheap bounding-box PREFILTER,
    // always paired with an exact DistanceMeters cut on the candidates it returns.
    public static (double LatDelta, double LngDelta) ApproxDegreeDelta(double lat, double radiusMeters)
    {
        const double metersPerDegreeLat = 111_000.0;
        var latDelta = radiusMeters / metersPerDegreeLat;
        var lngDelta = radiusMeters / (metersPerDegreeLat * Math.Cos(DegreesToRadians(lat)));
        return (latDelta, lngDelta);
    }

    // Approximate planar area in m² for a small polygon (a map-drawn shape, never more than a
    // few km across) — NetTopologySuite's own Polygon.Area is in square DEGREES (these geometries
    // are plain SRID 4326, not geography), so it isn't usable directly for a human-facing number
    // or a DENUE search radius. Same flat-earth approximation as ApproxDegreeDelta above (111,000 m
    // per degree of latitude, scaled by cos(lat) for longitude), evaluated at the polygon's own
    // centroid — fine at this scale, same trade-off this app already accepts for the other
    // estimates built on top of it (SocioeconomicScore, population-density's AGEB lookup).
    // Takes the general Geometry base (not just Polygon) because the caller may be passing a
    // repaired shape — GeomarketingController.AreaDemographics' own Buffer(0) repair, same as
    // ListingsController.Cma's, can turn a self-crossing Polygon into a MultiPolygon.
    public static double ApproxAreaSqM(Geometry geometry)
    {
        const double metersPerDegreeLat = 111_000.0;
        var centroidLat = geometry.Centroid.Y;
        var metersPerDegreeLng = metersPerDegreeLat * Math.Cos(DegreesToRadians(centroidLat));
        return geometry.Area * metersPerDegreeLat * metersPerDegreeLng;
    }

    private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;
}
