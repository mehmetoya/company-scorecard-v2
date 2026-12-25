using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// One-time links: 256-bit random keys, stored as SHA-256 only (spec 0010, R-7). The request is
/// anonymous; the user, and through the user the tenant, comes from the key's hash and nothing else.
/// </summary>
internal sealed class UserLinks(
    ScorecardDbContext db,
    DbContextOptions<ScorecardDbContext> options,
    IPasswordHasher<AppUser> hasher,
    LoginLock loginLock,
    ISecurityEvents events,
    TimeProvider clock) : IUserLinks
{
    public static string NewKey() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public async Task<LinkView?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        var user = await Valid(Hash(key), clock.GetUtcNow()).AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return null;
        }

        // The organization is read through its own tenant, not around the filter (ADR 0002).
        var scoped = new ScorecardDbContext(options, new LinkTenant(user.TenantId));
        await using (scoped.ConfigureAwait(false))
        {
            var organization = await scoped.Organizations.Select(o => o.Name).SingleAsync(cancellationToken).ConfigureAwait(false);
            var invitedBy = await scoped.Users.Where(u => u.Id == user.LinkCreatedByUserId && u.TenantId == user.TenantId)
                .Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            return new LinkView(
                user.Status == UserStatus.Invited ? LinkPurpose.Invitation : LinkPurpose.PasswordReset,
                user.Email ?? string.Empty,
                organization,
                invitedBy ?? string.Empty,
                user.Role);
        }
    }

    public async Task<bool> SetPasswordAsync(string key, string password, CancellationToken cancellationToken)
    {
        var hash = Hash(key);
        var now = clock.GetUtcNow();
        var found = await Valid(hash, now).AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            return false;
        }

        var passwordHash = hasher.HashPassword(found, password);
        var stamp = UserAccounts.NewStamp();
        var concurrency = UserAccounts.NewStamp();
        bool unlocked;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // One conditional UPDATE uses the link: of two parallel requests one wins (plan 0010, R-10).
            var used = await Valid(hash, now)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(u => u.PasswordHash, passwordHash)
                        .SetProperty(u => u.LinkKeyHash, (string?)null)
                        .SetProperty(u => u.LinkExpiresAt, (DateTimeOffset?)null)
                        .SetProperty(u => u.LinkCreatedByUserId, (Guid?)null)
                        .SetProperty(u => u.SecurityStamp, stamp)
                        .SetProperty(u => u.ConcurrencyStamp, concurrency),
                    cancellationToken).ConfigureAwait(false);
            if (used == 0)
            {
                return false;
            }

            // The row is locked now: this role is the current one. The holder of the link is the actor.
            var role = await db.Users.Where(u => u.Id == found.Id).Select(u => u.Role).SingleAsync(cancellationToken).ConfigureAwait(false);
            db.EventLog.Add(new EventLogEntry(
                Guid.CreateVersion7(now), found.TenantId, "User", found.Id,
                found.Status == UserStatus.Invited ? "user.activated" : "user.password_reset",
                UserAccounts.Describe(found.Status, role), UserAccounts.Describe(UserStatus.Active, role), found.Id, now));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await RefreshTokenStore.RevokeUserAsync(db, found.Id, now, cancellationToken).ConfigureAwait(false);
            unlocked = await loginLock.ReleaseAsync(found.Email ?? string.Empty, now, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (unlocked)
        {
            events.Record(SecurityEventKind.AccountUnlocked, found.TenantId, found.Id);
        }

        return true;
    }

    private IQueryable<AppUser> Valid(string hash, DateTimeOffset now) =>
        db.Users.Where(u => u.LinkKeyHash == hash && u.LinkExpiresAt > now && u.ClosedAt == null);

    private sealed class LinkTenant(Guid tenantId) : ITenantContext
    {
        public bool IsAuthenticated => false;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => tenantId;

        public Role Role => default;
    }
}
