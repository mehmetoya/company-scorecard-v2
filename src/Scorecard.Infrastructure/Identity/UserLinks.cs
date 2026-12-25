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
        var user = await Valid(db, Hash(key), clock.GetUtcNow()).AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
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

    /// <summary>
    /// Sets the password and ends everything the old one could still do: the sessions, and the open
    /// links this person created, because a stolen session may have made them (plan 0010, R-21).
    /// That touches colleagues' rows, so the organization's row is locked first, as every management
    /// write does: two Owners using links they made for each other run one after the other.
    /// </summary>
    public async Task<bool> SetPasswordAsync(string key, string password, CancellationToken cancellationToken)
    {
        var hash = Hash(key);
        var now = clock.GetUtcNow();
        var found = await Valid(db, hash, now).AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            return false;
        }

        var passwordHash = hasher.HashPassword(found, password);
        var stamp = UserAccounts.NewStamp();
        var concurrency = UserAccounts.NewStamp();
        bool unlocked;

        // The request has no tenant, and the filter would hide the organization's row from its lock.
        var scoped = new ScorecardDbContext(options, new LinkTenant(found.TenantId));
        await using var scopedDisposal = scoped.ConfigureAwait(false);
        var transaction = await scoped.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var locked = await LockOrganizationAsync(scoped, found.TenantId, cancellationToken).ConfigureAwait(false);
            if (!locked)
            {
                return false;
            }

            // One conditional UPDATE uses the link: of two parallel requests one wins (plan 0010, R-10).
            var used = await Valid(scoped, hash, now)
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
            var role = await scoped.Users.Where(u => u.Id == found.Id).Select(u => u.Role).SingleAsync(cancellationToken).ConfigureAwait(false);
            scoped.EventLog.Add(new EventLogEntry(
                Guid.CreateVersion7(now), found.TenantId, "User", found.Id,
                found.Status == UserStatus.Invited ? "user.activated" : "user.password_reset",
                UserAccounts.Describe(found.Status, role), UserAccounts.Describe(UserStatus.Active, role), found.Id, now));
            await scoped.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await RefreshTokenStore.RevokeUserAsync(scoped, found.Id, now, cancellationToken).ConfigureAwait(false);
            await EndCreatedByAsync(scoped, found.TenantId, found.Id, cancellationToken).ConfigureAwait(false);
            unlocked = await loginLock.ReleaseAsync(scoped, found.Email ?? string.Empty, now, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (unlocked)
        {
            events.Record(SecurityEventKind.AccountUnlocked, found.TenantId, found.Id);
        }

        return true;
    }

    /// <summary>
    /// The first lock of every write that may touch more than one user of an organization: an UPDATE
    /// that changes nothing. False when the context's tenant is not this organization.
    /// </summary>
    internal static async Task<bool> LockOrganizationAsync(ScorecardDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        await db.Organizations.Where(o => o.Id == tenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Name, o => o.Name), cancellationToken).ConfigureAwait(false) == 1;

    /// <summary>
    /// Ends the open links a person created. They live by the authority and the session that made them:
    /// one would open a colleague's account after either is gone (plan 0010, R-19, R-21). The caller
    /// holds the organization's lock, so no link is being used or created meanwhile.
    /// </summary>
    internal static Task<int> EndCreatedByAsync(ScorecardDbContext db, Guid tenantId, Guid creatorId, CancellationToken cancellationToken)
    {
        // Without a new stamp an Identity write that read the row before would bring the link back.
        var concurrency = UserAccounts.NewStamp();
        return db.Users.Where(u => u.TenantId == tenantId && u.LinkCreatedByUserId == creatorId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(u => u.LinkKeyHash, (string?)null)
                    .SetProperty(u => u.LinkExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(u => u.LinkCreatedByUserId, (Guid?)null)
                    .SetProperty(u => u.ConcurrencyStamp, concurrency),
                cancellationToken);
    }

    private static IQueryable<AppUser> Valid(ScorecardDbContext db, string hash, DateTimeOffset now) =>
        db.Users.Where(u => u.LinkKeyHash == hash && u.LinkExpiresAt > now && u.ClosedAt == null);

    private sealed class LinkTenant(Guid tenantId) : ITenantContext
    {
        public bool IsAuthenticated => false;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => tenantId;

        public Role Role => default;
    }
}
