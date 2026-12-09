namespace RealEstate.Api.Models.Entities;

// Persists what DenueService/GooglePlacesService otherwise cached only in IMemoryCache — found the
// hard way 2026-12-09: Google Places is billed per request, and an in-memory-only cache gets wiped
// clean by every EB app restart/deploy (and this project deploys/restarts often), so a cache meant
// to last 24h in practice often lasted minutes. Every listing publish/edit and every visitor's
// on-demand viability report calls this across all BusinessTypeCriteria rows (41 as of today), so a
// cold cache after a routine deploy means paying for the same lookups again needlessly. Keyed and
// shaped exactly like each service's own IMemoryCache key (service-prefixed, so one table safely
// serves both) — ValueJson holds whatever that service's own result type serializes to.
public class ExternalApiCacheEntry
{
    public string Key { get; set; } = string.Empty;
    public string ValueJson { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}
