using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

public interface IRefreshTokenService
{
    Task<(string rawToken, RefreshToken entity)> CreateAsync(Guid userId, string? ip);

    // Null if the token doesn't exist, is expired, or was already revoked (including the
    // already-redeemed-via-rotation case — callers that need to tell "expired" apart from
    // "reused" should check FindAnyAsync instead).
    Task<RefreshToken?> FindValidAsync(string rawToken);

    // Unlike FindValidAsync, returns a revoked/expired token too — used by the refresh endpoint
    // to detect reuse of an already-rotated token (RevokedAt set) versus a token that simply
    // doesn't exist.
    Task<RefreshToken?> FindAnyAsync(string rawToken);

    Task RevokeAsync(RefreshToken token, Guid? replacedByTokenId = null);

    Task RevokeAllForUserAsync(Guid userId);

    // Atomically claims `existingTokenId` (revokes it only if still unrevoked — see
    // RefreshTokenService.TryRotateAsync for why that has to be a conditional UPDATE rather than
    // a check-then-write) and, only if the claim succeeds, mints `newUserId`'s replacement and
    // links it — all as one DB transaction. Returns null if the claim was lost (token already
    // revoked/reused by a concurrent request), otherwise the new token. Doing the claim and the
    // mint-and-link as one unit (not three separate round trips) matters: splitting them left a
    // window where a DB failure or crash right after a successful claim revoked the old token with
    // no replacement ever recorded anywhere — a silent forced logout for that user.
    Task<(string rawToken, RefreshToken entity)?> TryRotateAsync(Guid existingTokenId, Guid newUserId, string? ip);
}
