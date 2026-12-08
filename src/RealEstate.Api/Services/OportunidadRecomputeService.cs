using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public interface IOportunidadRecomputeService
{
    // Recomputes OportunidadScore for one giro (giroKey given) or every giro in
    // BusinessTypeCriteria (giroKey null) against EVERY AgebPopulation this app has, not just a
    // viewport — see GeomarketingController's admin recompute endpoint for how this gets
    // triggered and why it isn't a scheduled job.
    Task RecomputeAsync(string? giroKey, CancellationToken cancellationToken = default);
}

public class OportunidadRecomputeService : IOportunidadRecomputeService
{
    // Bounds how many AGEBs are in flight to DENUE/Overpass at once — a region-wide run means
    // thousands of AGEBs x however many giros, and both are free, rate-limited external APIs the
    // live map feature also depends on; this deliberately throttles rather than firing every
    // lookup at once.
    private const int MaxConcurrency = 5;

    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly IOportunidadSignalCalculator _signalCalculator;
    private readonly ILogger<OportunidadRecomputeService> _logger;

    public OportunidadRecomputeService(
        IDbContextFactory<ApplicationDbContext> dbContextFactory,
        IOportunidadSignalCalculator signalCalculator,
        ILogger<OportunidadRecomputeService> logger)
    {
        _dbContextFactory = dbContextFactory;
        _signalCalculator = signalCalculator;
        _logger = logger;
    }

    private record AgebPoint(string Cvegeo, double Lat, double Lng);

    public async Task RecomputeAsync(string? giroKey, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var giros = await db.BusinessTypeCriteria.AsNoTracking()
            .Where(g => giroKey == null || g.Key == giroKey)
            .ToListAsync(cancellationToken);
        if (giros.Count == 0)
        {
            _logger.LogWarning("Oportunidad recompute: no matching giro for key {GiroKey}", giroKey);
            return;
        }

        var agebs = await db.AgebPopulations.AsNoTracking()
            .Select(a => new { a.Cvegeo, a.Boundary })
            .ToListAsync(cancellationToken);
        var points = agebs.Select(a => new AgebPoint(a.Cvegeo, a.Boundary.Centroid.Y, a.Boundary.Centroid.X)).ToList();

        _logger.LogInformation("Oportunidad recompute starting: {AgebCount} AGEBs x {GiroCount} giros", points.Count, giros.Count);

        // Vialidad doesn't depend on giro — computed once per AGEB here and reused for every
        // giro's row below, instead of re-asking Overpass the same question once per giro.
        var vialidadByCvegeo = await ComputeVialidadForAllAsync(points, cancellationToken);

        foreach (var giro in giros)
        {
            await RecomputeOneGiroAsync(points, giro, vialidadByCvegeo, cancellationToken);
        }

        _logger.LogInformation("Oportunidad recompute finished: {AgebCount} AGEBs x {GiroCount} giros", points.Count, giros.Count);
    }

    private async Task<Dictionary<string, (double? Score, string? Explanation)>> ComputeVialidadForAllAsync(List<AgebPoint> points, CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(MaxConcurrency);
        var results = new (string Cvegeo, double? Score, string? Explanation)[points.Count];

        var tasks = points.Select(async (point, i) =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                var (score, explanation) = await _signalCalculator.ComputeVialidadSignalAsync(point.Cvegeo, point.Lat, point.Lng, cancellationToken);
                results[i] = (point.Cvegeo, score, explanation);
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);

        return results.ToDictionary(r => r.Cvegeo, r => (r.Score, r.Explanation));
    }

    private async Task RecomputeOneGiroAsync(
        List<AgebPoint> points,
        BusinessTypeCriteria giro,
        Dictionary<string, (double? Score, string? Explanation)> vialidadByCvegeo,
        CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(MaxConcurrency);
        var raw = new DemandSignal[points.Count];

        var tasks = points.Select(async (point, i) =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                raw[i] = await _signalCalculator.ComputeDemandSignalAsync(point.Cvegeo, point.Lat, point.Lng, giro, cancellationToken);
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);

        // Percentil region-wide: ranked against every AGEB computed in THIS run for this giro —
        // the whole point of this service existing instead of OportunidadService's own live,
        // viewport-scoped ranking. Ranked by HuffCapturedDemand (modelo de Huff), not a raw
        // habitantes-por-tienda ratio — see OportunidadSignalCalculator's own comment.
        var ranked = points
            .Select((point, i) => new { point.Cvegeo, raw[i].HuffCapturedDemand })
            .Where(r => r.HuffCapturedDemand is not null)
            .OrderBy(r => r.HuffCapturedDemand)
            .ToList();
        var rankedCount = ranked.Count;
        var percentileByCvegeo = new Dictionary<string, double>();
        for (var i = 0; i < rankedCount; i++)
        {
            percentileByCvegeo[ranked[i].Cvegeo] = rankedCount > 1 ? Math.Round(i / (double)(rankedCount - 1) * 100, 1) : 50.0;
        }

        var computedAt = DateTime.UtcNow;
        var rows = points.Select((point, i) =>
        {
            var r = raw[i];
            var (vialidadScore, vialidadExplanation) = vialidadByCvegeo.TryGetValue(point.Cvegeo, out var v) ? v : (null, null);
            return new OportunidadScore
            {
                Cvegeo = point.Cvegeo,
                GiroKey = giro.Key,
                HuffCapturedDemand = r.HuffCapturedDemand,
                DemandaPercentil = percentileByCvegeo.TryGetValue(point.Cvegeo, out var p) ? p : (double?)null,
                PoblacionVecindad = r.PoblacionVecindad,
                NeighborCount = r.NeighborCount,
                OfertaVecindad = r.OfertaVecindad,
                OfertaEnPoligono = r.OfertaEnPoligono,
                SameBrandNearby = r.SameBrandNearby,
                OfertaDataSource = r.OfertaDataSource,
                VialidadScore = vialidadScore,
                VialidadExplanation = vialidadExplanation,
                ComputedAt = computedAt
            };
        }).ToList();

        // Delete-then-insert for this giro's rows — simpler than per-AGEB upsert diffing, and a
        // region-wide run already recomputes every AGEB for this giro in one pass, so there's
        // never a stale row left over from a smaller previous run.
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await db.OportunidadScores.Where(s => s.GiroKey == giro.Key).ExecuteDeleteAsync(cancellationToken);
        await db.OportunidadScores.AddRangeAsync(rows, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Oportunidad recompute: giro {Giro} done, {Count} AGEBs, {RankedCount} ranked", giro.Key, points.Count, rankedCount);
    }
}
