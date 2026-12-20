using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// 256-bit random tokens, stored as SHA-256 only. Each sign-in is a family; each refresh rotates
/// (spec 0002). Reads users and tokens by token hash, outside any tenant: this is the identity store.
/// </summary>
internal sealed class RefreshTokenStore(ScorecardDbContext db, IOptions<JwtOptions> options, LoginProtectionOptions protection, TimeProvider clock)
    : IRefreshTokenStore
{
    public async Task<IssuedToken> CreateAsync(AuthenticatedUser user, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var family = Guid.CreateVersion7(now);
        var (issued, _) = Add(family, user.UserId, user.TenantId, now.Add(options.Value.RefreshTokenLifetime), now);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return issued;
    }

    public async Task<RotationResult> RotateAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Hash(token);
        var now = clock.GetUtcNow();
        var found = await (from t in db.RefreshTokens.AsNoTracking()
                           join u in db.Users on t.UserId equals u.Id
                           where t.TokenHash == hash && u.TenantId == t.TenantId
                           select new { Token = t, u.Role, u.DisplayName })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (found is null || found.Token.RevokedAt is not null || found.Token.ExpiresAt <= now)
        {
            return RotationResult.Expired;
        }

        var current = found.Token;
        var user = new AuthenticatedUser(current.UserId, current.TenantId, found.Role, found.DisplayName);
        var rotatedAt = current.RotatedAt;
        if (rotatedAt is null)
        {
            // One conditional update picks a single winner when two refreshes race (plan R-2).
            var won = await db.RefreshTokens
                .Where(t => t.Id == current.Id && t.RotatedAt == null)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.RotatedAt, now), cancellationToken).ConfigureAwait(false);
            if (won == 1)
            {
                var (next, nextId) = Add(current.FamilyId, current.UserId, current.TenantId, current.ExpiresAt, now);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await db.RefreshTokens.Where(t => t.Id == current.Id)
                    .ExecuteUpdateAsync(u => u.SetProperty(t => t.ReplacedById, nextId), cancellationToken).ConfigureAwait(false);
                return await StillAliveAsync(current.FamilyId, now, cancellationToken).ConfigureAwait(false)
                    ? new RotationResult(RotationStatus.Rotated, user, next)
                    : RotationResult.Expired;
            }

            rotatedAt = await db.RefreshTokens.AsNoTracking().Where(t => t.Id == current.Id)
                .Select(t => t.RotatedAt).FirstAsync(cancellationToken).ConfigureAwait(false);
        }

        if (now - rotatedAt <= protection.ReuseGrace)
        {
            // Another tab of the same browser refreshed a moment ago: same family, a sibling token
            // (only hashes are stored, so the first successor cannot be handed out again; plan R-1).
            var (sibling, _) = Add(current.FamilyId, current.UserId, current.TenantId, current.ExpiresAt, now);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return await StillAliveAsync(current.FamilyId, now, cancellationToken).ConfigureAwait(false)
                ? new RotationResult(RotationStatus.Rotated, user, sibling)
                : RotationResult.Expired;
        }

        // A used token after the grace window: it was stolen. End the whole family (spec 0002, R-2).
        await RevokeFamilyByIdAsync(current.FamilyId, now, cancellationToken).ConfigureAwait(false);
        return new RotationResult(RotationStatus.ReuseDetected, user, null);
    }

    public async Task RevokeFamilyAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Hash(token);
        var family = await db.RefreshTokens.AsNoTracking().Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (family is { } id)
        {
            await RevokeFamilyByIdAsync(id, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A token added while the family was being revoked must not outlive it (review round 1, L-1):
    /// revoked meanwhile → revoke again, which now covers the new row too.
    /// </summary>
    private async Task<bool> StillAliveAsync(Guid family, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!await db.RefreshTokens.AnyAsync(t => t.FamilyId == family && t.RevokedAt != null, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        await RevokeFamilyByIdAsync(family, now, cancellationToken).ConfigureAwait(false);
        return false;
    }

    private Task<int> RevokeFamilyByIdAsync(Guid family, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.RefreshTokens.Where(t => t.FamilyId == family && t.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.RevokedAt, now), cancellationToken);

    private (IssuedToken Issued, Guid Id) Add(Guid family, Guid userId, Guid tenantId, DateTimeOffset expires, DateTimeOffset now)
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var id = Guid.CreateVersion7(now);
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = id,
            FamilyId = family,
            UserId = userId,
            TenantId = tenantId,
            TokenHash = Hash(token),
            CreatedAt = now,
            ExpiresAt = expires,
        });
        return (new IssuedToken(token, expires), id);
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
