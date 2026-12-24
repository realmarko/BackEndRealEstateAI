using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Distance;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;

namespace RealEstate.Api.Services;

public record NearbyWaterFeature(string? Name, string Fclass, double DistanceMeters);
public record NearbyRailway(string? Name, string Fclass, double DistanceMeters);

// Distance from a point to the nearest mapped river/canal/lake or railway track (WaterFeature/
// WaterBody/RailwaySegment — see database/data-imports/osm-water-railways/), for the CONAGUA
// zona-federal / derecho-de-vía deal-breakers planned in ViabilityAnalysisService
// (docs/gemini-code-1797282605652.md). Water distance is now a real hard blocker there
// (ViabilityAnalysisService.WaterZonaFederalMeters, a verified Ley de Aguas Nacionales figure).
// Railway distance stays informational only — unlike the river figure, no verified derecho-de-vía
// width was found (it varies by track type under ARTF norms), and this codebase already got
// burned once inventing an unverified per-giro threshold (ViabilityAnalysisService's own comment
// on PrefersHighTraffic) — so it stays a display-only field until a real number is confirmed.
//
// Same bbox-prefilter shape as every other *Proximity helper here (FraccionamientoProximity,
// AgebNeighborhood), but the exact-distance step is NearestPoints against the real line/polygon
// geometry (not a centroid or a single lat/lng column) — a river's closest point to a lot is
// rarely its midpoint, and treating a thin line as a point would make a lot right next to one end
// of a long river read as "far away."
public static class WaterRailwayProximity
{
    public const double DefaultSearchRadiusMeters = 500;

    public static async Task<NearbyWaterFeature?> FindNearestWaterAsync(
        ApplicationDbContext db, double lat, double lng, double radiusMeters, CancellationToken cancellationToken = default,
        string[]? fclasses = null)
    {
        var (latDelta, lngDelta) = GeoFactory.ApproxDegreeDelta(lat, radiusMeters);
        var bbox = GeoFactory.CreateBoundingBox(lat - latDelta, lng - lngDelta, lat + latDelta, lng + lngDelta);
        var point = GeoFactory.Instance.CreatePoint(new Coordinate(lng, lat));

        var lines = await db.WaterFeatures.AsNoTracking()
            .Where(w => w.Path.Intersects(bbox) && (fclasses == null || fclasses.Contains(w.Fclass)))
            .Select(w => new { w.Name, w.Fclass, Geometry = w.Path })
            .ToListAsync(cancellationToken);
        var polygons = await db.WaterBodies.AsNoTracking()
            .Where(w => w.Boundary.Intersects(bbox) && (fclasses == null || fclasses.Contains(w.Fclass)))
            .Select(w => new { w.Name, w.Fclass, Geometry = w.Boundary })
            .ToListAsync(cancellationToken);

        return lines.Concat(polygons)
            .Select(w =>
            {
                var nearest = DistanceOp.NearestPoints(point, w.Geometry);
                return new NearbyWaterFeature(w.Name, w.Fclass, GeoFactory.DistanceMeters(lat, lng, nearest[1].Y, nearest[1].X));
            })
            .Where(w => w.DistanceMeters <= radiusMeters)
            .OrderBy(w => w.DistanceMeters)
            .FirstOrDefault();
    }

    public static async Task<NearbyRailway?> FindNearestRailwayAsync(
        ApplicationDbContext db, double lat, double lng, double radiusMeters, CancellationToken cancellationToken = default)
    {
        var (latDelta, lngDelta) = GeoFactory.ApproxDegreeDelta(lat, radiusMeters);
        var bbox = GeoFactory.CreateBoundingBox(lat - latDelta, lng - lngDelta, lat + latDelta, lng + lngDelta);
        var point = GeoFactory.Instance.CreatePoint(new Coordinate(lng, lat));

        var segments = await db.RailwaySegments.AsNoTracking()
            .Where(r => r.Path.Intersects(bbox))
            .Select(r => new { r.Name, r.Fclass, r.Path })
            .ToListAsync(cancellationToken);

        return segments
            .Select(r =>
            {
                var nearest = DistanceOp.NearestPoints(point, r.Path);
                return new NearbyRailway(r.Name, r.Fclass, GeoFactory.DistanceMeters(lat, lng, nearest[1].Y, nearest[1].X));
            })
            .Where(r => r.DistanceMeters <= radiusMeters)
            .OrderBy(r => r.DistanceMeters)
            .FirstOrDefault();
    }
}
