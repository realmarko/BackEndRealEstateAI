using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;

namespace RealEstate.Api.Services;

// Places results used to be stored whole (name, address, rating) under these keys, which Google's
// terms don't allow. Nothing reads them any more; this deletes them.
public class LegacyPlacesCacheCleanup : BackgroundService
{
    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly ILogger<LegacyPlacesCacheCleanup> _logger;

    public LegacyPlacesCacheCleanup(IDbContextFactory<ApplicationDbContext> dbContextFactory, ILogger<LegacyPlacesCacheCleanup> logger)
    {
        _dbContextFactory = dbContextFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(stoppingToken);
            var rows = await db.ExternalApiCacheEntries
                .Where(e => e.Key.StartsWith("places:") || e.Key.StartsWith("places-details:") || e.Key.StartsWith("places-type:"))
                .ExecuteDeleteAsync(stoppingToken);
            if (rows > 0) _logger.LogInformation("Deleted {Rows} stored Places responses", rows);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Could not delete stored Places responses");
        }
    }
}
