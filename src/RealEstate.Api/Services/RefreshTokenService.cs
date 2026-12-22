using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RealEstate.Api.Data;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public class RefreshTokenService : IRefreshTokenService
{
    private readonly ApplicationDbContext _db;
    private readonly JwtOptions _options;

    public RefreshTokenService(ApplicationDbContext db, IOptions<JwtOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<(string rawToken, RefreshToken entity)> CreateAsync(Guid userId, string? ip)
    {
        // 256 bits of randomness, base64url (no padding) so it's safe in a JSON body/URL without
        // escaping — this is the value the client stores and sends back; only its hash is ever
        // persisted here.
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = Hash(rawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(_options.RefreshTokenDays),
            CreatedByIp = ip
        };

        _db.RefreshTokens.Add(entity);
        await _db.SaveChangesAsync();

        return (rawToken, entity);
    }

    public async Task<RefreshToken?> FindValidAsync(string rawToken)
    {
        var token = await FindAnyAsync(rawToken);
        return token is not null && token.RevokedAt is null && token.ExpiresAt > DateTime.UtcNow
            ? token
            : null;
    }

    public Task<RefreshToken?> FindAnyAsync(string rawToken) =>
        _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == Hash(rawToken));

    public async Task RevokeAsync(RefreshToken token, Guid? replacedByTokenId = null)
    {
        token.RevokedAt = DateTime.UtcNow;
        token.ReplacedByTokenId = replacedByTokenId;
        await _db.SaveChangesAsync();
    }

    public Task RevokeAllForUserAsync(Guid userId) =>
        _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));

    public async Task<(string rawToken, RefreshToken entity)?> TryRotateAsync(Guid existingTokenId, Guid newUserId, string? ip)
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = newUserId,
            TokenHash = Hash(rawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(_options.RefreshTokenDays),
            CreatedByIp = ip
        };

        // CreateExecutionStrategy: EnableRetryOnFailure (Program.cs) requires a user-initiated
        // transaction to run inside the strategy so a transient failure retries the whole unit,
        // not just whichever single statement was in flight.
        //
        // The conditional claim (RevokedAt == null), the new token's insert, and linking the old
        // token to it all happen in this one transaction — not as three separate round trips (an
        // earlier version of this method split the claim out into its own TryClaimAsync call,
        // which left a window where a DB failure or crash right after a successful claim revoked
        // the old token with no replacement ever recorded, a silent forced logout for that user).
        var claimed = false;
        await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();

            // A conditional UPDATE, not a read-then-write — closes the race where two requests
            // presenting the same still-valid token (e.g. two browser tabs both refreshing around
            // the same moment) could otherwise both pass an in-memory "not revoked yet" check and
            // each mint their own child token from it.
            var claimedCount = await _db.RefreshTokens
                .Where(t => t.Id == existingTokenId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
            if (claimedCount == 0)
            {
                claimed = false;
                return;
            }

            _db.RefreshTokens.Add(entity);
            await _db.SaveChangesAsync();
            await _db.RefreshTokens
                .Where(t => t.Id == existingTokenId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReplacedByTokenId, entity.Id));
            await transaction.CommitAsync();
            claimed = true;
        });

        return claimed ? (rawToken, entity) : null;
    }

    private static string Hash(string rawToken) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken)));
}
