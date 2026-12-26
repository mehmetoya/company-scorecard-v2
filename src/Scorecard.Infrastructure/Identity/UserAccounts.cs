using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// The users table has no tenant filter (docs/architecture.md, rule 4): every query here names the
/// caller's tenant. A write locks the organization's row, then the user's, before it reads anything
/// it decides on, so two Owners demoting each other run one after the other (plan 0010, R-2).
/// The lock is an UPDATE that changes nothing: no raw SQL, no filter bypass.
/// </summary>
internal sealed class UserAccounts(ScorecardDbContext db, ITenantContext caller, ICallerSession session, ILookupNormalizer normalizer, TimeProvider clock) : IUserAccounts
{
    public async Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken)
    {
        var tenantId = caller.TenantId;
        var users = await db.Users.AsNoTracking().Where(u => u.TenantId == tenantId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        return [.. users.Select(u => View(u, now)).OrderBy(u => u.DisplayName, StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true)).ThenBy(u => u.Email, StringComparer.Ordinal)];
    }

    public async Task<Result<UserChange>> InviteAsync(string displayName, string email, Role role, TimeSpan linkLifetime, CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (await LockAsActiveOwnerAsync(cancellationToken).ConfigureAwait(false) is { } refusal)
            {
                return Result<UserChange>.Fail(refusal);
            }

            // R-2: one e-mail in the whole product, compared the way Identity looks it up (Known trap, H-2).
            var normalized = normalizer.NormalizeEmail(email);
            if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalized, cancellationToken).ConfigureAwait(false))
            {
                return Result<UserChange>.Fail(UserRules.EmailUnavailable);
            }

            var now = clock.GetUtcNow();
            var user = new AppUser
            {
                Id = Guid.CreateVersion7(now),
                TenantId = caller.TenantId,
                DisplayName = displayName,
                Email = email,
                NormalizedEmail = normalized,
                UserName = email,
                NormalizedUserName = normalizer.NormalizeName(email),
                SecurityStamp = NewStamp(),
                Role = role,
            };
            var key = IssueLink(user, linkLifetime, now);
            db.Users.Add(user);
            Log(user, "user.invited", null, now);
            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Another organization took the e-mail in the meantime: the same answer.
                db.ChangeTracker.Clear();
                return Result<UserChange>.Fail(UserRules.EmailUnavailable);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result<UserChange>.Ok(new UserChange(View(user, now), key, user.LinkExpiresAt));
        }
    }

    public async Task<Result<UserChange>> ChangeAsync(Guid id, Func<UserAccount, int, UserDecision> decide, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decide);
        var tenantId = caller.TenantId;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (await LockAsActiveOwnerAsync(cancellationToken).ConfigureAwait(false) is { } refusal)
            {
                return Result<UserChange>.Fail(refusal);
            }

            var locked = await db.Users.Where(u => u.Id == id && u.TenantId == tenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, u => u.DisplayName), cancellationToken).ConfigureAwait(false);
            if (locked == 0)
            {
                return Result<UserChange>.Fail(UserRules.NotFound);
            }

            var user = await db.Users.SingleAsync(u => u.Id == id && u.TenantId == tenantId, cancellationToken).ConfigureAwait(false);
            var otherActiveOwners = await ActiveOwners().CountAsync(u => u.Id != id, cancellationToken).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            var decision = decide(View(user, now), otherActiveOwners);
            if (decision.Refusal is not null)
            {
                return Result<UserChange>.Fail(decision.Refusal);
            }

            if (decision.EventType is null)
            {
                return Result<UserChange>.Ok(new UserChange(View(user, now), null, null));
            }

            var before = Describe(user);
            if (decision.Remove)
            {
                // A user without a password never acted, so no record names them but the log's id.
                var removed = View(user, now);
                db.Users.Remove(user);
                db.EventLog.Add(new EventLogEntry(Guid.CreateVersion7(now), tenantId, "User", id, decision.EventType, before, null, caller.UserId, now));
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return Result<UserChange>.Ok(new UserChange(removed, null, null));
            }

            var wasActiveOwner = IsActiveOwner(user);
            var key = Apply(user, decision, now);
            Log(user, decision.EventType, before, now);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (decision.EndSessions)
            {
                await RefreshTokenStore.RevokeUserAsync(db, user.Id, now, cancellationToken).ConfigureAwait(false);
            }

            if (wasActiveOwner && !IsActiveOwner(user))
            {
                await UserLinks.EndCreatedByAsync(db, tenantId, user.Id, cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result<UserChange>.Ok(new UserChange(View(user, now), key, key is null ? null : user.LinkExpiresAt));
        }
    }

    /// <summary>The status and role as the event log records them: "Active Sales". Never a name, an e-mail or a link (R-8).</summary>
    internal static string Describe(AppUser user) => Describe(user.Status, user.Role);

    internal static string Describe(UserStatus status, Role role) => $"{status} {role}";

    internal static string NewStamp() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// Serializes user management in the organization, then asks the database whether the caller is
    /// still an active Owner: the access token of a demoted Owner lives up to 15 minutes more and
    /// must not be enough to take the role back (plan 0010, R-3). Being an Owner is not enough either:
    /// after a password reset, a stolen token would turn its last minutes into a link that opens the
    /// account for good, so the stamp in the token must still be the user's current one (R-20). The
    /// stamp changes when all sessions of the user end together (role change, closing, new password);
    /// a sign-out or a detected refresh reuse ends one session only, so the token's own family must
    /// still live too (B-39). The client answers a 401 with a refresh, which only a
    /// session that still lives survives.
    /// </summary>
    private async Task<AppError?> LockAsActiveOwnerAsync(CancellationToken cancellationToken)
    {
        var tenantId = caller.TenantId;
        var callerId = caller.UserId;
        var locked = await UserLinks.LockOrganizationAsync(db, tenantId, cancellationToken).ConfigureAwait(false);
        var owner = locked
            ? await ActiveOwners().Where(u => u.Id == callerId).Select(u => new { u.SecurityStamp }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;
        if (owner is null)
        {
            return UserRules.NotOwner;
        }

        return session.SessionHash == AccessTokenIssuer.SessionHash(owner.SecurityStamp ?? string.Empty)
            && session.FamilyId is { } family
            && await RefreshTokenStore.IsAliveAsync(db, family, callerId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false)
            ? null
            : RefreshCommandHandler.SessionExpired;
    }

    private IQueryable<AppUser> ActiveOwners()
    {
        var tenantId = caller.TenantId;
        return db.Users.Where(u => u.TenantId == tenantId && u.Role == Role.Owner && u.ClosedAt == null && u.PasswordHash != null);
    }

    private static bool IsActiveOwner(AppUser user) => user is { Role: Role.Owner, Status: UserStatus.Active };

    private string? Apply(AppUser user, UserDecision decision, DateTimeOffset now)
    {
        user.Role = decision.NewRole ?? user.Role;
        if (decision.Closed is { } closed)
        {
            user.ClosedAt = closed ? now : null;
            user.LinkKeyHash = null;
            user.LinkExpiresAt = null;
            user.LinkCreatedByUserId = null;
        }

        if (decision.EndSessions)
        {
            // A sign-in or refresh in flight compares this stamp before it writes a token (plan 0010, R-4).
            user.SecurityStamp = NewStamp();
        }

        user.ConcurrencyStamp = NewStamp();
        return decision.NewLink is { } lifetime ? IssueLink(user, lifetime, now) : null;
    }

    private string IssueLink(AppUser user, TimeSpan lifetime, DateTimeOffset now)
    {
        var key = UserLinks.NewKey();
        user.LinkKeyHash = UserLinks.Hash(key);
        user.LinkExpiresAt = now.Add(lifetime);
        user.LinkCreatedByUserId = caller.UserId;
        return key;
    }

    private void Log(AppUser user, string eventType, string? before, DateTimeOffset now) =>
        db.EventLog.Add(new EventLogEntry(Guid.CreateVersion7(now), user.TenantId, "User", user.Id, eventType, before, Describe(user), caller.UserId, now));

    private static UserAccount View(AppUser user, DateTimeOffset now)
    {
        var expiresAt = user.Status == UserStatus.Invited ? user.LinkExpiresAt : null;
        return new UserAccount(user.Id, user.DisplayName, user.Email ?? string.Empty, user.Role, user.Status, expiresAt, expiresAt <= now);
    }
}
