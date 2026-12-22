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

// Batched + resumable (added 2026-12-08, after repeated real incidents: an EB restart/deploy
// landing mid-run killed a 45-60+ minute recompute outright, with zero progress kept, because the
// old design computed every AGEB in memory and only wrote to the DB once at the very end — see
// git history for RecomputeOneGiroAsync's previous shape). Now each giro's AGEBs are processed in
// small batches, each batch's raw signals persisted immediately (OportunidadRecomputeRun tracks
// how far a giro's current run has gotten) — a crash mid-run loses at most one batch's worth of
// work, and the NEXT call for that same giro resumes from where it left off instead of starting
// over. DemandaPercentil (which needs every AGEB's HuffCapturedDemand ranked together) is filled
// in by a separate, fast final pass once every batch is done — no external API calls in that pass,
// just reading back what's already persisted.
public class OportunidadRecomputeService : IOportunidadRecomputeService
{
    // Bounds how many AGEBs are in flight to DENUE/Overpass at once — a region-wide run means
    // thousands of AGEBs x however many giros, and both are free, rate-limited external APIs the
    // live map feature also depends on; this deliberately throttles rather than firing every
    // lookup at once.
    private const int MaxConcurrency = 5;

    // How many AGEBs' worth of progress can be lost to an interruption — small enough that a
    // deploy landing mid-batch costs at most a couple of minutes of re-work (at MaxConcurrency=5,
    // ~100 AGEBs is a few dozen sequential waves), large enough that writing a batch isn't itself a
    // meaningful fraction of the total DB traffic for a run of several thousand AGEBs.
    private const int BatchSize = 100;

    // Found the hard way 2026-12-08/09: ComputeDemandSignalAsync's own DENUE/Places calls are each
    // bounded (5s), but its DB-side neighbor-population lookup (AgebNeighborhood.FindNearbyAsync)
    // is not — and the batch loop's own Task.WhenAll has nothing bounding it either, since this
    // whole pipeline is invoked with CancellationToken.None from the controller. A single AGEB
    // hanging on that query (observed: a pharmacy-giro run stalled dead at a fixed AGEB count for
    // 50+ minutes with no exception, no advisory lock held, nothing in pg_stat_activity — i.e. the
    // task was stuck, not merely slow) silently wedges that entire 100-AGEB batch's Task.WhenAll
    // forever, with no log line and no way to tell "stuck" apart from "still working" short of
    // reading raw DB state. Same defensive pattern ComputeVialidadSignalAsync's own 8s CancelAfter
    // already uses — now every giro-specific per-AGEB computation gets the same guarantee.
    private static readonly TimeSpan PerAgebTimeout = TimeSpan.FromSeconds(30);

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

        // Acquire every giro's advisory lock UP FRONT, before the expensive vialidad phase —
        // found in review 2026-12-09: the lock used to be acquired only after vialidad finished,
        // so two overlapping calls for the SAME giro (confirmed to actually happen in prod) each
        // burned a full ~1h45m Overpass pass before either one noticed the collision. Locking
        // first means a duplicate trigger for an already-running giro bails out immediately
        // instead of paying that cost for nothing. Each GiroLock's own lock/connection is released
        // as soon as THAT giro's batches finish (the inner loop below), not held for every other
        // giro's processing too — Released guards against the outer finally double-releasing one
        // that already was.
        var giroLocks = new List<GiroLock>();
        try
        {
            foreach (var giro in giros)
            {
                var lockDb = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
                try
                {
                    await lockDb.Database.OpenConnectionAsync(cancellationToken);
                    var acquired = (await lockDb.Database.SqlQueryRaw<bool>("SELECT pg_try_advisory_lock(hashtext({0}))", giro.Key).ToListAsync(cancellationToken)).Single();
                    if (!acquired)
                    {
                        _logger.LogWarning("Oportunidad recompute: giro {Giro} already has a recompute running elsewhere — skipping this call", giro.Key);
                        await lockDb.Database.CloseConnectionAsync();
                        await lockDb.DisposeAsync();
                        continue;
                    }
                }
                catch
                {
                    // Lock acquisition itself failed (connection hiccup, cancellation) before this
                    // giro ever made it into giroLocks — the outer finally only cleans up entries in
                    // that list, so this one would otherwise leak its connection.
                    await lockDb.DisposeAsync();
                    throw;
                }
                giroLocks.Add(new GiroLock(giro, lockDb));
            }

            if (giroLocks.Count == 0)
            {
                _logger.LogInformation("Oportunidad recompute: every requested giro is already running elsewhere for key {GiroKey} — nothing to do", giroKey);
                return;
            }

            _logger.LogInformation("Oportunidad recompute starting: {AgebCount} AGEBs x {GiroCount} giros", points.Count, giroLocks.Count);

            // Vialidad doesn't depend on giro — computed once per AGEB here and reused for every
            // giro's row below, instead of re-asking Overpass the same question once per giro. Not
            // itself persisted/resumable independently of a giro's own batches (see this class's own
            // comment) — on a resumed run this gets recomputed fresh, same as before; lower-risk and
            // lower-cost than the giro-specific DENUE/Huff work the batching below actually protects.
            var vialidadByCvegeo = await ComputeVialidadForAllAsync(points, cancellationToken);

            foreach (var giroLock in giroLocks)
            {
                try
                {
                    await RecomputeOneGiroLockedAsync(points, giroLock.Giro, vialidadByCvegeo, cancellationToken);
                }
                finally
                {
                    await giroLock.LockDb.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(hashtext({0}))", giroLock.Giro.Key);
                    await giroLock.LockDb.Database.CloseConnectionAsync();
                    await giroLock.LockDb.DisposeAsync();
                    giroLock.Released = true;
                }
            }

            _logger.LogInformation("Oportunidad recompute finished: {AgebCount} AGEBs x {GiroCount} giros", points.Count, giroLocks.Count);
        }
        finally
        {
            foreach (var giroLock in giroLocks.Where(g => !g.Released))
            {
                await giroLock.LockDb.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(hashtext({0}))", giroLock.Giro.Key);
                await giroLock.LockDb.Database.CloseConnectionAsync();
                await giroLock.LockDb.DisposeAsync();
            }
        }
    }

    private sealed class GiroLock(BusinessTypeCriteria giro, ApplicationDbContext lockDb)
    {
        public BusinessTypeCriteria Giro => giro;
        public ApplicationDbContext LockDb => lockDb;
        public bool Released { get; set; }
    }

    private async Task<Dictionary<string, (double? Score, string? Explanation)>> ComputeVialidadForAllAsync(List<AgebPoint> points, CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(MaxConcurrency);
        var results = new (string Cvegeo, double? Score, string? Explanation)[points.Count];

        // This phase has no other visibility anywhere (not persisted, no OportunidadRecomputeRun
        // row until it finishes) — found the hard way 2026-12-08: a pharmacy recompute looked
        // identical to "never started" for hours across several retriggers, when it was really
        // just still working through this phase with nothing to show for it in the meantime.
        var completed = 0;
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
                var done = Interlocked.Increment(ref completed);
                if (done % 100 == 0 || done == points.Count)
                    _logger.LogInformation("Oportunidad recompute: vialidad phase {Done}/{Total} AGEBs", done, points.Count);
            }
        });
        await Task.WhenAll(tasks);

        return results.ToDictionary(r => r.Cvegeo, r => (r.Score, r.Explanation));
    }

    // Postgres session-level advisory lock, keyed by giro, now acquired up front in RecomputeAsync
    // (before vialidad) rather than here — found in review 2026-12-08: without it, two overlapping
    // calls for the SAME giro (confirmed to actually happen — 3 concurrent recompute calls for one
    // giro were found running in prod logs earlier this same day) could race on
    // StartOrResumeRunAsync/FinishRunAsync and corrupt the run's own bookkeeping (one execution's
    // FinishRunAsync marking the OTHER's still-in-progress run "finished" and deleting its
    // not-yet-caught-up rows).
    private async Task RecomputeOneGiroLockedAsync(
        List<AgebPoint> points,
        BusinessTypeCriteria giro,
        Dictionary<string, (double? Score, string? Explanation)> vialidadByCvegeo,
        CancellationToken cancellationToken)
    {
        var (runId, remaining) = await StartOrResumeRunAsync(points, giro.Key, cancellationToken);

        using var gate = new SemaphoreSlim(MaxConcurrency);
        var doneCount = points.Count - remaining.Count;

        foreach (var batch in remaining.Chunk(BatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var rows = new OportunidadScore[batch.Length];
            var tasks = batch.Select(async (point, i) =>
            {
                await gate.WaitAsync(cancellationToken);
                try
                {
                    DemandSignal r;
                    using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        timeoutCts.CancelAfter(PerAgebTimeout);
                        try
                        {
                            r = await _signalCalculator.ComputeDemandSignalAsync(point.Cvegeo, point.Lat, point.Lng, giro, timeoutCts.Token);
                        }
                        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                        {
                            _logger.LogWarning("Oportunidad recompute: demand signal for AGEB {Cvegeo}, giro {Giro} exceeded {Timeout} — skipping, treating as unavailable", point.Cvegeo, giro.Key, PerAgebTimeout);
                            r = new DemandSignal(null, 0, null, null, null, null, null);
                        }
                    }
                    var (vialidadScore, vialidadExplanation) = vialidadByCvegeo.TryGetValue(point.Cvegeo, out var v) ? v : (null, null);
                    rows[i] = new OportunidadScore
                    {
                        Cvegeo = point.Cvegeo,
                        GiroKey = giro.Key,
                        RecomputeRunId = runId,
                        HuffCapturedDemand = r.HuffCapturedDemand,
                        // Percentil needs every AGEB's HuffCapturedDemand ranked together — filled
                        // in by the final pass below, once every batch (including ones from a
                        // previous, interrupted call) is done.
                        DemandaPercentil = null,
                        PoblacionVecindad = r.PoblacionVecindad,
                        NeighborCount = r.NeighborCount,
                        OfertaVecindad = r.OfertaVecindad,
                        OfertaEnPoligono = r.OfertaEnPoligono,
                        SameBrandNearby = r.SameBrandNearby,
                        OfertaDataSource = r.OfertaDataSource,
                        VialidadScore = vialidadScore,
                        VialidadExplanation = vialidadExplanation,
                        ComputedAt = DateTime.UtcNow
                    };
                }
                finally
                {
                    gate.Release();
                }
            });
            await Task.WhenAll(tasks);

            // Upsert this batch: a Cvegeo being (re)written here can only be one this run hasn't
            // already persisted (StartOrResumeRunAsync excluded whatever's already done), but an
            // OLDER, now-superseded run may have left a row for the same (Cvegeo, GiroKey) — delete
            // before insert rather than ExecuteUpdateAsync, since a fresh run's very first batch
            // needs to replace rows a completed previous run left behind, not merge onto them.
            // Delete+insert wrapped in one transaction — found in review 2026-12-08: as two separate
            // round trips, a crash between them left a batch's Cvegeos with no row at all until the
            // next resume reprocessed them (self-healing, but needless rework); one transaction means
            // either both happen or neither does.
            await using var batchDb = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            var cvegeosInBatch = rows.Select(r => r.Cvegeo).ToList();
            // A user-initiated transaction has to run inside the execution strategy, not just
            // under it, now that EnableRetryOnFailure is on (Program.cs): the strategy needs to
            // retry the delete+insert+commit as one unit on a transient failure, not just the
            // first statement — see Microsoft's "Connection Resiliency" docs on this exact pitfall.
            await batchDb.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var batchTransaction = await batchDb.Database.BeginTransactionAsync(cancellationToken);
                await batchDb.OportunidadScores.Where(s => s.GiroKey == giro.Key && cvegeosInBatch.Contains(s.Cvegeo)).ExecuteDeleteAsync(cancellationToken);
                await batchDb.OportunidadScores.AddRangeAsync(rows, cancellationToken);
                await batchDb.SaveChangesAsync(cancellationToken);
                await batchTransaction.CommitAsync(cancellationToken);
            });

            doneCount += batch.Length;
            _logger.LogInformation("Oportunidad recompute: giro {Giro} batch persisted, {Done}/{Total} AGEBs", giro.Key, doneCount, points.Count);
        }

        await FinishRunAsync(giro.Key, runId, points.Count, cancellationToken);
    }

    // Looks up (or starts) this giro's tracked run. Resumes it — same RunId, only the AGEBs not
    // already written under it — when a previous call for this exact giro was interrupted before
    // finishing (FinishedAt still null) and the AGEB count hasn't moved since (a mismatch means the
    // dataset changed underneath it — e.g. a new AGEB import — so resuming against a stale set
    // would be wrong; starting fresh is the safe call there). Otherwise starts a brand new run.
    private async Task<(Guid RunId, List<AgebPoint> Remaining)> StartOrResumeRunAsync(List<AgebPoint> points, string giroKey, CancellationToken cancellationToken)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var run = await db.OportunidadRecomputeRuns.FirstOrDefaultAsync(r => r.GiroKey == giroKey, cancellationToken);

        if (run is not null && run.FinishedAt is null && run.TotalAgebs == points.Count)
        {
            var alreadyDone = (await db.OportunidadScores.AsNoTracking()
                .Where(s => s.GiroKey == giroKey && s.RecomputeRunId == run.RunId)
                .Select(s => s.Cvegeo)
                .ToListAsync(cancellationToken))
                .ToHashSet();
            _logger.LogInformation("Oportunidad recompute: resuming giro {Giro}, {Done}/{Total} AGEBs already done", giroKey, alreadyDone.Count, points.Count);
            return (run.RunId, points.Where(p => !alreadyDone.Contains(p.Cvegeo)).ToList());
        }

        var runId = Guid.NewGuid();
        if (run is null)
        {
            db.OportunidadRecomputeRuns.Add(new OportunidadRecomputeRun { GiroKey = giroKey, RunId = runId, TotalAgebs = points.Count, StartedAt = DateTime.UtcNow });
        }
        else
        {
            run.RunId = runId;
            run.TotalAgebs = points.Count;
            run.StartedAt = DateTime.UtcNow;
            run.FinishedAt = null;
        }
        await db.SaveChangesAsync(cancellationToken);
        return (runId, points);
    }

    // Fast, no external calls: ranks by HuffCapturedDemand (same as before) over whatever this run
    // persisted, fills in DemandaPercentil, drops any row for this giro NOT from this run (a stale
    // leftover from an older, now-fully-superseded run — RecomputeRunId null included, for rows
    // written before this column existed), and marks the run finished.
    private async Task FinishRunAsync(string giroKey, Guid runId, int totalAgebs, CancellationToken cancellationToken)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var scores = await db.OportunidadScores.Where(s => s.GiroKey == giroKey && s.RecomputeRunId == runId).ToListAsync(cancellationToken);
        var ranked = scores.Where(s => s.HuffCapturedDemand is not null).OrderBy(s => s.HuffCapturedDemand).ToList();
        for (var i = 0; i < ranked.Count; i++)
        {
            ranked[i].DemandaPercentil = ranked.Count > 1 ? Math.Round(i / (double)(ranked.Count - 1) * 100, 1) : 50.0;
        }

        await db.OportunidadScores
            .Where(s => s.GiroKey == giroKey && (s.RecomputeRunId == null || s.RecomputeRunId != runId))
            .ExecuteDeleteAsync(cancellationToken);

        // Defense in depth alongside the advisory lock in RecomputeOneGiroAsync (which should
        // already make this impossible): only mark THIS run finished, never someone else's —
        // found in review 2026-12-08 as the one place a race could otherwise mark a different,
        // still-in-progress run "finished" out from under it.
        var run = await db.OportunidadRecomputeRuns.FirstOrDefaultAsync(r => r.GiroKey == giroKey && r.RunId == runId, cancellationToken);
        if (run is null)
        {
            _logger.LogWarning("Oportunidad recompute: giro {Giro}'s run row no longer matches RunId {RunId} at finish time — not marking it finished", giroKey, runId);
            return;
        }
        run.FinishedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Oportunidad recompute: giro {Giro} done, {Count} AGEBs, {RankedCount} ranked", giroKey, totalAgebs, ranked.Count);
    }
}
