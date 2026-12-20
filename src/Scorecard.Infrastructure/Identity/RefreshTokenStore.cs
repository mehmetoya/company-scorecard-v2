using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// 256-bit random tokens, stored as SHA-256 only. Rotation and reuse detection arrive in spec 0002.
/// Reads users and tokens by token hash, outside any tenant: this is the identity store.
/// </summary>
internal sealed class RefreshTokenStore(ScorecardDbContext db, IOptions<JwtOptions> options, TimeProvider clock) : IRefreshTokenStore
{
    public async Task<IssuedToken> CreateAsync(AuthenticatedUser user, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var expires = now.Add(options.Value.RefreshTokenLifetime);
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.CreateVersion7(now),
            UserId = user.UserId,
            TenantId = user.TenantId,
            TokenHash = Hash(token),
            CreatedAt = now,
            ExpiresAt = expires,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new IssuedToken(token, expires);
    }

    public async Task<AuthenticatedUser?> FindActiveAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Hash(token);
        var now = clock.GetUtcNow();
        var row = await (from t in db.RefreshTokens
                         join u in db.Users on t.UserId equals u.Id
                         where t.TokenHash == hash && t.RevokedAt == null && t.ExpiresAt > now && u.TenantId == t.TenantId
                         select new { u.Id, u.TenantId, u.Role, u.DisplayName })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null ? null : new AuthenticatedUser(row.Id, row.TenantId, row.Role, row.DisplayName);
    }

    public async Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Hash(token);
        var row = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.RevokedAt == null, cancellationToken).ConfigureAwait(false);
        if (row is not null)
        {
            row.RevokedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
