using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Lifts the sign-in lock when a user proves the account is theirs with a one-time link (spec 0010,
/// R-5). Only the failures and the lock are cleared: the row and its pending count stay,
/// so the attempts in flight are still counted (spec 0011, R-3).
/// </summary>
internal sealed class LoginLock(ILookupNormalizer normalizer)
{
    /// <summary>True when a lock was still running. Runs in the caller's transaction, on its context.</summary>
    public async Task<bool> ReleaseAsync(ScorecardDbContext db, string email, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = LoginThrottle.Key(normalizer, email);
        var lifted = await db.LoginThrottle.Where(e => e.EmailHash == key && e.LockedUntil > now)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.FailedCount, 0).SetProperty(e => e.LockedUntil, (DateTimeOffset?)null).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);
        await db.LoginThrottle.Where(e => e.EmailHash == key && e.LockedUntil == null && e.FailedCount > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.FailedCount, 0).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);
        return lifted == 1;
    }
}
