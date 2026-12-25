using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Removes identity store rows nothing can use any more (spec 0011, R-2). Like the rest of the
/// identity store it works outside any tenant. Safe to repeat and to run in parallel.
/// </summary>
public sealed class IdentityCleanup(ScorecardDbContext db, LoginProtectionOptions options, TimeProvider clock)
{
    public async Task<(int Tokens, int Counters)> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        // Every token of a chain carries the chain's end, so a chain goes as a whole: until then its
        // used tokens stay, and reuse detection with them.
        var tokens = await db.RefreshTokens
            .Where(t => t.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        // An ended lock stays one more lock period, so the next sign-in can still record the unlock.
        var stale = now - options.LockoutDuration;
        var counters = await db.LoginThrottle
            .Where(e => e.UpdatedAt <= stale && (e.LockedUntil == null || e.LockedUntil <= stale))
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return (tokens, counters);
    }
}
