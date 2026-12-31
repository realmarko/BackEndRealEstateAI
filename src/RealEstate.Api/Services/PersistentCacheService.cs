using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RealEstate.Api.Data;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public interface IPersistentCacheService
{
    // Same shape as IMemoryCache.GetOrCreateAsync, but survives an app restart/deploy — see
    // ExternalApiCacheEntry's own comment for why that distinction matters for a billed API.
    // factory is only ever invoked on a real cache miss (DB included, not just this process's own
    // memory), so a caller already paying per call through it never pays twice for the same key
    // just because the process restarted.
    Task<T> GetOrCreateAsync<T>(string key, TimeSpan duration, Func<Task<T>> factory, CancellationToken cancellationToken = default);

    // Read-only: the stored value if it hasn't expired, otherwise null. Never calls anything or
    // writes, for a caller that may use what's already paid for but not buy more.
    Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class;

    // When the stored value expires, or null if there is none.
    Task<DateTime?> ExpiresAtAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<DateTime?>(null);
}

public class PersistentCacheService : IPersistentCacheService
{
    private readonly IMemoryCache _memoryCache;
    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly ILogger<PersistentCacheService> _logger;

    public PersistentCacheService(IMemoryCache memoryCache, IDbContextFactory<ApplicationDbContext> dbContextFactory, ILogger<PersistentCacheService> logger)
    {
        _memoryCache = memoryCache;
        _dbContextFactory = dbContextFactory;
        _logger = logger;
    }

    public async Task<T> GetOrCreateAsync<T>(string key, TimeSpan duration, Func<Task<T>> factory, CancellationToken cancellationToken = default)
    {
        var (found, stored) = await ReadAsync<T>(key, cancellationToken);
        if (found) return stored!;

        var fresh = await factory();

        // ON CONFLICT upsert, not a separate SELECT-then-insert/update — concurrent callers for the
        // same still-uncached key (routine during a region-wide recompute, see
        // OportunidadRecomputeService) would otherwise race on which one gets to INSERT first and
        // throw a unique-violation on the loser.
        var json = JsonSerializer.Serialize(fresh);
        var expiresAt = DateTime.UtcNow.Add(duration);
        await using (var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO external_api_cache_entries (key, value_json, expires_at)
                VALUES ({key}, {json}, {expiresAt})
                ON CONFLICT (key) DO UPDATE SET value_json = EXCLUDED.value_json, expires_at = EXCLUDED.expires_at",
                cancellationToken);
        }

        _memoryCache.Set(key, fresh, duration);
        return fresh;
    }

    public async Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class =>
        (await ReadAsync<T>(key, cancellationToken)).Value;

    public async Task<DateTime?> ExpiresAtAsync(string key, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.ExternalApiCacheEntries.AsNoTracking()
            .Where(e => e.Key == key && e.ExpiresAt > DateTime.UtcNow)
            .Select(e => (DateTime?)e.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<(bool Found, T? Value)> ReadAsync<T>(string key, CancellationToken cancellationToken)
    {
        // L1: this process's own memory — avoids a DB round trip for the common case of the same
        // key asked again soon after, within the same running process.
        if (_memoryCache.TryGetValue(key, out T? cached))
            return (true, cached);

        // L2: the DB-backed entry, which outlives any single process.
        await using (var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken))
        {
            var entry = await db.ExternalApiCacheEntries.AsNoTracking()
                .FirstOrDefaultAsync(e => e.Key == key && e.ExpiresAt > DateTime.UtcNow, cancellationToken);
            if (entry is not null)
            {
                try
                {
                    var cachedValue = JsonSerializer.Deserialize<T>(entry.ValueJson)!;
                    // The DB row's own remaining lifetime, not a fresh `duration` — rehydrating
                    // into memory with the full duration every time would let this process keep
                    // serving a value past the 24h this entry was actually meant to live for.
                    _memoryCache.Set(key, cachedValue, entry.ExpiresAt - DateTime.UtcNow);
                    return (true, cachedValue);
                }
                catch (JsonException ex)
                {
                    // Shouldn't happen (this process wrote the only shape it ever writes), but a
                    // corrupt/stale row is better treated as a miss than as a hard failure.
                    _logger.LogWarning(ex, "Persistent cache entry for key {Key} failed to deserialize — treating as a miss", key);
                }
            }
        }

        return (false, default);
    }
}
