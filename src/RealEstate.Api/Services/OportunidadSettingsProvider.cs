using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RealEstate.Api.Data;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public interface IOportunidadSettingsProvider
{
    // Always returns a value — the single row is seeded by its own migration, so there's no
    // "not configured yet" state to handle at call sites.
    Task<OportunidadSettings> GetAsync(CancellationToken cancellationToken = default);
}

// Cached read of the single admin-editable OportunidadSettings row (see its own comment) — same
// shape as BusinessTypeCriteriaController's own cache: 1h TTL, explicitly invalidated by the PUT
// endpoint rather than relying on the TTL alone, so an admin's change takes effect immediately
// instead of up to an hour later. Read by every AGEB-level calculation (Blend/Huff), so this stays
// an in-memory cache hit after the first call, not a DB round trip per AGEB.
public class OportunidadSettingsProvider : IOportunidadSettingsProvider
{
    public const string CacheKey = "oportunidad:settings";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);

    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly IMemoryCache _cache;

    public OportunidadSettingsProvider(IDbContextFactory<ApplicationDbContext> dbContextFactory, IMemoryCache cache)
    {
        _dbContextFactory = dbContextFactory;
        _cache = cache;
    }

    public async Task<OportunidadSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        return (await _cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            return await db.OportunidadSettings.AsNoTracking().SingleAsync(cancellationToken);
        }))!;
    }
}
