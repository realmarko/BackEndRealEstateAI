using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;

namespace RealEstate.Api.Services;

// One AGEB within radiusMeters of a point, centroid-to-centroid — Population/SocioeconomicScore
// carried along so a caller never needs a second round trip for either. Lat/Lng are this AGEB's
// OWN centroid (not the query point's) — OportunidadSignalCalculator's Huff-model demand split
// needs each neighbor's own position to measure its distance to a THIRD point (a competitor),
// which DistanceMeters (distance to the query point only) can't answer. Boundary is this AGEB's
// own real polygon — OportunidadSignalCalculator's competitor filter uses the UNION of every
// neighbor's Boundary as the real "vecindad" shape, not just a circle around the query point
// (a circle can include a point administratively outside the zone, e.g. across a highway).
public record NearbyAgeb(string Cvegeo, int Population, double? SocioeconomicScore, double Lat, double Lng, double DistanceMeters, Geometry Boundary);

// Shared by AppreciationPotentialService (its own "socioeconomic convergence" signal) and
// OportunidadService ("población de vecindad" for the mapa de oportunidad) — both need "AGEBs
// within radiusMeters of a point", extracted here instead of each keeping its own copy of the
// same bbox-prefilter-then-exact-distance shape every other *Proximity helper in this codebase
// already uses (see FraccionamientoProximity, InfrastructureProjectProximity).
public static class AgebNeighborhood
{
    // excludeCvegeo lets a caller already standing on one AGEB ask for its neighbors without
    // that AGEB answering its own query (AppreciationPotentialService's own use) — null when the
    // caller has no single "home" AGEB to exclude (OportunidadService scores several AGEBs in one
    // request, each as its own centroid, none of which should exclude itself from a DIFFERENT
    // AGEB's neighbor search).
    public static async Task<List<NearbyAgeb>> FindNearbyAsync(
        ApplicationDbContext db, double lat, double lng, double radiusMeters, string? excludeCvegeo, CancellationToken cancellationToken = default)
    {
        var (latDelta, lngDelta) = GeoFactory.ApproxDegreeDelta(lat, radiusMeters);
        var bbox = GeoFactory.CreateBoundingBox(lat - latDelta, lng - lngDelta, lat + latDelta, lng + lngDelta);

        var query = db.AgebPopulations.AsNoTracking().Where(a => a.Boundary.Intersects(bbox));
        if (excludeCvegeo is not null) query = query.Where(a => a.Cvegeo != excludeCvegeo);

        // Boundary materialized (not Select-projected to .Centroid) because NetTopologySuite's
        // Centroid isn't one of the spatial members Npgsql translates to SQL — same reason
        // GeomarketingController's own AGEB endpoints compute centroids in memory, after
        // ToListAsync, rather than inside the query.
        var candidates = await query
            .Select(a => new { a.Cvegeo, a.Population, a.SocioeconomicScore, a.Boundary })
            .ToListAsync(cancellationToken);

        return candidates
            .Select(a =>
            {
                var centroid = a.Boundary.Centroid;
                return new NearbyAgeb(a.Cvegeo, a.Population, a.SocioeconomicScore, centroid.Y, centroid.X, GeoFactory.DistanceMeters(lat, lng, centroid.Y, centroid.X), a.Boundary);
            })
            .Where(a => a.DistanceMeters <= radiusMeters)
            .OrderBy(a => a.DistanceMeters)
            .ToList();
    }
}
