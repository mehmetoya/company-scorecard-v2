using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Every change is one conditional UPDATE (Known trap: read-increment-save loses counts under
/// parallel requests). PostgreSQL re-checks the WHERE on the row it locks, so the attempt limit holds.
/// </summary>
internal sealed class LoginThrottle(ScorecardDbContext db, ILookupNormalizer normalizer, LoginProtectionOptions options, TimeProvider clock)
    : ILoginThrottle
{
    private const int MaxReserveAttempts = 10;

    public async Task<LockState> BeginAttemptAsync(string email, CancellationToken cancellationToken)
    {
        var key = Key(email);
        var now = clock.GetUtcNow();

        // A lock that ran out starts a fresh count; only one request sees it end.
        var unlocked = await db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil != null && e.LockedUntil <= now)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.FailedCount, 0).SetProperty(e => e.LockedUntil, (DateTimeOffset?)null).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);

        // Reservations that never closed (a crash, a lost database call) count at most one lock
        // period: with no attempt for that long the count starts again (review round 2, H-1).
        var max = options.MaxFailedAttempts;
        var stale = now - options.LockoutDuration;
        await db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil == null && e.FailedCount >= max && e.UpdatedAt <= stale)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.FailedCount, 0).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);

        // A successful sign-in deletes the row under attempts still in flight (B-22). So "locked" is
        // only ever answered from a row that says so; a missing row means try again.
        for (var attempt = 0; attempt < MaxReserveAttempts; attempt++)
        {
            if (await ReserveAsync(key, now, cancellationToken).ConfigureAwait(false) || await InsertFirstAsync(key, now, cancellationToken).ConfigureAwait(false))
            {
                return unlocked == 1 ? LockState.JustUnlocked : LockState.Open;
            }

            // Locked, or every allowed attempt is already in flight.
            if (await db.LoginThrottle.AnyAsync(e => e.EmailHash == key && (e.LockedUntil != null || e.FailedCount >= max), cancellationToken).ConfigureAwait(false))
            {
                return LockState.Locked;
            }
        }

        // The row kept appearing and disappearing: refuse rather than let an uncounted attempt in.
        return LockState.Locked;
    }

    public async Task<bool> RecordFailureAsync(string email, CancellationToken cancellationToken)
    {
        var key = Key(email);
        var now = clock.GetUtcNow();
        var max = options.MaxFailedAttempts;
        var until = now.Add(options.LockoutDuration);
        var locked = await db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil == null && e.FailedCount >= max)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.LockedUntil, until).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);
        return locked == 1;
    }

    public Task RecordSuccessAsync(string email, CancellationToken cancellationToken)
    {
        var key = Key(email);
        return db.LoginThrottle.Where(e => e.EmailHash == key && e.LockedUntil == null).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The first attempt for this e-mail creates its row; false when the row already exists.</summary>
    private async Task<bool> InsertFirstAsync(string key, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await db.LoginThrottle.AnyAsync(e => e.EmailHash == key, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            db.LoginThrottle.Add(new LoginThrottleEntry { EmailHash = key, FailedCount = 1, UpdatedAt = now });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another first attempt inserted the row.
            return false;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>One more attempt, if the e-mail is not locked and has attempts left.</summary>
    private async Task<bool> ReserveAsync(string key, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var max = options.MaxFailedAttempts;
        var reserved = await db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil == null && e.FailedCount < max)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.FailedCount, e => e.FailedCount + 1).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);
        return reserved == 1;
    }

    // Known trap (spec 0002 review, H-2): the key uses Identity's own normalizer, so "ſelim@…" and
    // "selim@…", which reach the same account, share one counter.
    private string Key(string email) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizer.NormalizeEmail(email) ?? string.Empty)));
}
