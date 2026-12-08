namespace RealEstate.Api.Models.Entities;

// Tracks one giro's most recent region-wide recompute "run" so OportunidadRecomputeService can
// resume a crashed/deploy-interrupted run instead of starting over — the whole reason this exists
// (see that service's own comment). One row per GiroKey (upsert on every recompute call, whether
// starting fresh or resuming). FinishedAt null means the run is either still in progress or was
// interrupted (a restart/deploy killing the process) — either way, the next recompute call for
// this same GiroKey resumes it rather than redoing every AGEB from scratch, as long as the AGEB
// count hasn't changed (TotalAgebs mismatch means the dataset moved under it — e.g. a new AGEB
// import — so starting fresh is safer than resuming against a stale set).
public class OportunidadRecomputeRun
{
    public string GiroKey { get; set; } = string.Empty;

    // Stamped onto every OportunidadScore row this run writes (see that entity's own
    // RecomputeRunId) — lets the final ranking pass and the cleanup-of-stale-rows step both select
    // "everything this run has touched" without relying on timestamps, which a long-running or
    // resumed run could make ambiguous.
    public Guid RunId { get; set; }

    public int TotalAgebs { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
}
