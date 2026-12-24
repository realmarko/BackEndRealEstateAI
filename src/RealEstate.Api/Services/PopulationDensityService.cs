using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;

namespace RealEstate.Api.Services;

public interface IPopulationDensityService
{
    // 2020-census population living within radiusMeters of (lat, lng): every AGEB (INEGI's
    // smallest census geography) the circle touches counts in proportion to the share of its area
    // inside it. Returns null when the circle touches no imported urban AGEB.
    Task<PopulationDensityDto?> GetAsync(double lat, double lng, int radiusMeters = PopulationDensityService.DefaultRadiusMeters, CancellationToken cancellationToken = default);
}

public record AgebShare(Geometry Boundary, int Population, double? SocioeconomicScore, string? SocioeconomicLevel, double AreaSqKm, int CensusYear);

public class PopulationDensityService : IPopulationDensityService
{
    // What screens with no giro of their own (listing page, map, comparison) show.
    public const int DefaultRadiusMeters = 1000;

    // 2020 census data never changes until a future census is imported (a deploy-time event,
    // not something that happens while the app is running), so this TTL only bounds a
    // cold-start worst case, same reasoning as the other reference-data caches.
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);
    // Rounds the point to ~11m precision so nearby re-queries share a cache entry.
    private const int CoordinatePrecision = 4;

    private readonly ApplicationDbContext _db;
    private readonly IMemoryCache _cache;

    public PopulationDensityService(ApplicationDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<PopulationDensityDto?> GetAsync(double lat, double lng, int radiusMeters = DefaultRadiusMeters, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"population-density:{Math.Round(lat, CoordinatePrecision)}:{Math.Round(lng, CoordinatePrecision)}:{radiusMeters}";

        return await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            var circle = Circle(lat, lng, radiusMeters);
            var agebs = await _db.AgebPopulations
                .AsNoTracking()
                .Where(a => a.Boundary.Intersects(circle))
                .ToListAsync(cancellationToken);
            return Aggregate(circle, agebs.Select(a => new AgebShare(
                a.Boundary, a.Population, a.SocioeconomicScore, a.EstimatedSocioeconomicLevel?.ToString(), a.AreaSqKm, a.CensusYear)));
        });
    }

    // A circle on the ground, expressed in degrees: longitude degrees shrink with latitude.
    public static Polygon Circle(double lat, double lng, double radiusMeters)
    {
        const int Segments = 64;
        var latDegrees = radiusMeters / 111_320.0;
        var lngDegrees = latDegrees / Math.Cos(lat * Math.PI / 180);
        var ring = new Coordinate[Segments + 1];
        for (var i = 0; i < Segments; i++)
        {
            var angle = 2 * Math.PI * i / Segments;
            ring[i] = new Coordinate(lng + lngDegrees * Math.Cos(angle), lat + latDegrees * Math.Sin(angle));
        }
        ring[Segments] = ring[0].Copy();
        return GeoFactory.Instance.CreatePolygon(ring);
    }

    // Population is split by area (assumes each AGEB is evenly populated). The socioeconomic score
    // is the population-weighted average; the level is the one most of those people live in.
    public static PopulationDensityDto? Aggregate(Geometry circle, IEnumerable<AgebShare> agebs)
    {
        double population = 0, areaSqKm = 0, scoreSum = 0, scoredPopulation = 0;
        var levels = new Dictionary<string, double>();
        var censusYear = 0;

        foreach (var ageb in agebs)
        {
            var boundary = ageb.Boundary.IsValid ? ageb.Boundary : GeometryFixer.Fix(ageb.Boundary);
            if (boundary.Area <= 0) continue;
            var fraction = Math.Min(1.0, boundary.Intersection(circle).Area / boundary.Area);
            if (fraction <= 0) continue;

            var people = ageb.Population * fraction;
            population += people;
            areaSqKm += ageb.AreaSqKm * fraction;
            censusYear = Math.Max(censusYear, ageb.CensusYear);
            if (ageb.SocioeconomicScore is { } score)
            {
                scoreSum += score * people;
                scoredPopulation += people;
            }
            if (ageb.SocioeconomicLevel is { } level) levels[level] = levels.GetValueOrDefault(level) + people;
        }

        if (censusYear == 0) return null;

        return new PopulationDensityDto
        {
            Population = (int)Math.Round(population),
            AreaSqKm = areaSqKm,
            DensityPerSqKm = areaSqKm > 0 ? population / areaSqKm : 0,
            CensusYear = censusYear,
            SocioeconomicScore = scoredPopulation > 0 ? scoreSum / scoredPopulation : null,
            EstimatedSocioeconomicLevel = levels.Count > 0 ? levels.MaxBy(l => l.Value).Key : null
        };
    }
}
