using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;

namespace RealEstate.Api.Services;

// PopulationDensityService reports the whole AGEB (INEGI census block) containing a point as that
// point's "nearby population" — a known approximation (see its own comment), not a true radius.
// When a river/canal or railway actually crosses that AGEB, treating its far side as equally
// reachable overstates how many of those people are realistic customers for a business at this
// exact point (see docs/gemini-code-1797282605652.md and the Río Atoyac /propiedades/
// 52ed4bd5-7f1a-4ad3-9a17-2618ed43bce8 case that prompted this, 2026-12-15). This does NOT need a
// routing engine: the AGEB's own population is already a flat density assumption over its area, so
// splitting that same polygon by the barrier and keeping only the point's own side is a consistent
// way to scale it down — not a claim about real travel times, just "this much less of the area, by
// the same assumption the raw number already made."
public static class CatchmentBarrier
{
    // Finds what fraction of agebBoundary's area is on the same side as (lat, lng) once every
    // mapped river/canal/lake/railway crossing it is cut out. Returns 1.0 (no discount) when
    // nothing crosses it, the crossing doesn't actually split it in two, or the split geometry
    // comes back invalid — a missed discount is a safer failure than an exaggerated one.
    public static async Task<double> ReachableFractionAsync(
        ApplicationDbContext db, Geometry agebBoundary, double lat, double lng, CancellationToken cancellationToken = default)
    {
        var totalArea = agebBoundary.Area;
        if (totalArea <= 0) return 1.0;

        var point = GeoFactory.Instance.CreatePoint(new Coordinate(lng, lat));

        var waterLines = await db.WaterFeatures.AsNoTracking()
            .Where(w => w.Path.Intersects(agebBoundary))
            .Select(w => w.Path)
            .ToListAsync(cancellationToken);
        var waterBodies = await db.WaterBodies.AsNoTracking()
            .Where(w => w.Boundary.Intersects(agebBoundary))
            .Select(w => w.Boundary)
            .ToListAsync(cancellationToken);
        var railways = await db.RailwaySegments.AsNoTracking()
            .Where(r => r.Path.Intersects(agebBoundary))
            .Select(r => r.Path)
            .ToListAsync(cancellationToken);

        var barriers = waterLines.Concat(waterBodies).Concat(railways).ToList();
        if (barriers.Count == 0) return 1.0;

        try
        {
            var remaining = agebBoundary;
            foreach (var barrier in barriers)
            {
                // A river/rail LineString has zero width, so Difference alone wouldn't separate
                // the polygon into two pieces — buffer it into a thin strip first (~2 m; only
                // needs to force a real gap, not measure anything) so the pieces end up genuinely
                // disconnected instead of touching at a single line.
                var strip = barrier is Polygon or MultiPolygon ? barrier : barrier.Buffer(0.00002);
                remaining = remaining.Difference(strip);
            }

            // Compared against the ORIGINAL part count, not a hardcoded 1 — an AGEB can already be
            // a MultiPolygon on its own (a real but unrelated INEGI cartography quirk), and that
            // alone must not read as "a barrier split this."
            if (remaining.NumGeometries <= agebBoundary.NumGeometries) return 1.0;

            double sameSideArea = 0;
            for (var i = 0; i < remaining.NumGeometries; i++)
            {
                var piece = remaining.GetGeometryN(i);
                if (piece.Contains(point))
                {
                    sameSideArea += piece.Area;
                }
            }

            // The point itself can land exactly on a removed strip (right at the barrier) —
            // nothing "contains" it then, so there's no honest side to prefer over the other.
            if (sameSideArea <= 0) return 1.0;

            return Math.Min(1.0, sameSideArea / totalArea);
        }
        catch (TopologyException)
        {
            return 1.0;
        }
    }
}
