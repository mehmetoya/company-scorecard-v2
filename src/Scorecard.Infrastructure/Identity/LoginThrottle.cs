using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Failures and attempts still being checked are counted apart, and together never exceed the limit
/// (spec 0011, R-3). Every change is one conditional UPDATE (Known trap: read-increment-save loses
/// counts under parallel requests); PostgreSQL re-checks the WHERE on the row it locks.
/// </summary>
internal sealed class LoginThrottle(ScorecardDbContext db, ILookupNormalizer normalizer, LoginProtectionOptions options, TimeProvider clock)
    : ILoginThrottle
{
    private static readonly TimeSpan FirstPause = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMilliseconds(400);

    public async Task<LockState> BeginAttemptAsync(string email, CancellationToken cancellationToken)
    {
        var key = Key(normalizer, email);
        var max = options.MaxFailedAttempts;

        // Real elapsed time, statements included, not the injected clock: this only bounds how long
        // the request is held, no rule depends on it.
        var waiting = Stopwatch.StartNew();
        for (var round = 0; ; round++)
        {
            // The statements that reserve do not take the request's token: a hang-up in the middle of
            // one could commit a reservation nobody knows about.
            cancellationToken.ThrowIfCancellationRequested();
            var now = clock.GetUtcNow();
            if (await UnlockAndReserveAsync(key, now).ConfigureAwait(false))
            {
                return LockState.JustUnlocked;
            }

            await ExpireAbandonedAsync(key, now).ConfigureAwait(false);
            if (await ReserveAsync(key, now).ConfigureAwait(false) || await InsertFirstAsync(key, now).ConfigureAwait(false))
            {
                return LockState.Open;
            }

            // "Locked" is only ever answered from a row that says so (B-22).
            if (await db.LoginThrottle.AnyAsync(e => e.EmailHash == key && (e.LockedUntil != null || e.FailedCount >= max), cancellationToken).ConfigureAwait(false))
            {
                return LockState.Locked;
            }

            // The open attempts hold every free slot: wait for one to close.
            var left = options.AttemptWait - waiting.Elapsed;
            if (left <= TimeSpan.Zero)
            {
                return LockState.Busy;
            }

            var pause = Pause(round);
            await Task.Delay(pause < left ? pause : left, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>A password check takes a moment, so three short pauses; then longer ones, easy on the database.</summary>
    private static TimeSpan Pause(int round) =>
        round < 3 ? FirstPause : round < 6 ? FirstPause * (1 << (round - 2)) : LongestPause;

    public async Task<bool> RecordFailureAsync(string email, CancellationToken cancellationToken)
    {
        var key = Key(normalizer, email);
        var now = clock.GetUtcNow();
        var max = options.MaxFailedAttempts;
        var until = now.Add(options.LockoutDuration);
        await db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil == null)
            .ExecuteUpdateAsync(
                u => u.SetProperty(e => e.FailedCount, e => e.FailedCount + 1)
                    .SetProperty(e => e.PendingCount, e => e.PendingCount > 0 ? e.PendingCount - 1 : 0)
                    .SetProperty(e => e.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        // Of the failures that reach the limit together, one writes the lock and reports it.
        var locked = await db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil == null && e.FailedCount >= max)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.LockedUntil, until).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);
        return locked == 1;
    }

    /// <summary>
    /// The row stays: deleting it would also forget the guesses in flight and let more than the
    /// limit through. The daily cleanup removes it.
    /// </summary>
    public Task RecordSuccessAsync(string email, CancellationToken cancellationToken)
    {
        var key = Key(normalizer, email);
        var now = clock.GetUtcNow();
        return db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil == null)
            .ExecuteUpdateAsync(
                u => u.SetProperty(e => e.FailedCount, 0)
                    .SetProperty(e => e.PendingCount, e => e.PendingCount > 0 ? e.PendingCount - 1 : 0)
                    .SetProperty(e => e.UpdatedAt, now),
                cancellationToken);
    }

    /// <summary>
    /// A lock that ran out starts a fresh count. Unlocking and reserving are one statement: the one
    /// request that sees the lock end also gets a slot, so the event is neither lost nor repeated.
    /// </summary>
    private async Task<bool> UnlockAndReserveAsync(string key, DateTimeOffset now) =>
        await db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil != null && e.LockedUntil <= now)
            .ExecuteUpdateAsync(
                u => u.SetProperty(e => e.FailedCount, 0)
                    .SetProperty(e => e.PendingCount, 1)
                    .SetProperty(e => e.LockedUntil, (DateTimeOffset?)null)
                    .SetProperty(e => e.UpdatedAt, now),
                CancellationToken.None)
            .ConfigureAwait(false) == 1;

    /// <summary>
    /// Attempts that never closed (a crash, a lost database call) give their slots back one lock period
    /// after the last recorded activity on the e-mail, not after they began: every attempt that
    /// gets a slot or closes restarts the period; one refused as Busy does not. The same goes for a full count whose lock was never written.
    /// </summary>
    private Task<int> ExpireAbandonedAsync(string key, DateTimeOffset now)
    {
        var max = options.MaxFailedAttempts;
        var stale = now - options.LockoutDuration;
        return db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil == null && e.UpdatedAt <= stale && (e.PendingCount > 0 || e.FailedCount >= max))
            .ExecuteUpdateAsync(
                u => u.SetProperty(e => e.FailedCount, e => e.FailedCount >= max ? 0 : e.FailedCount)
                    .SetProperty(e => e.PendingCount, 0)
                    .SetProperty(e => e.UpdatedAt, now),
                CancellationToken.None);
    }

    /// <summary>One more attempt, if the e-mail is not locked and has a slot left.</summary>
    private async Task<bool> ReserveAsync(string key, DateTimeOffset now)
    {
        var max = options.MaxFailedAttempts;
        var reserved = await db.LoginThrottle
            .Where(e => e.EmailHash == key && e.LockedUntil == null && e.FailedCount + e.PendingCount < max)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.PendingCount, e => e.PendingCount + 1).SetProperty(e => e.UpdatedAt, now), CancellationToken.None)
            .ConfigureAwait(false);
        return reserved == 1;
    }

    /// <summary>The first attempt for this e-mail creates its row; false when the row already exists.</summary>
    private async Task<bool> InsertFirstAsync(string key, DateTimeOffset now)
    {
        if (await db.LoginThrottle.AnyAsync(e => e.EmailHash == key, CancellationToken.None).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            db.LoginThrottle.Add(new LoginThrottleEntry { EmailHash = key, PendingCount = 1, UpdatedAt = now });
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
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

    // Known trap (spec 0002 review, H-2): the key uses Identity's own normalizer, so "ſelim@…" and
    // "selim@…", which reach the same account, share one counter.
    internal static string Key(ILookupNormalizer normalizer, string email) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizer.NormalizeEmail(email) ?? string.Empty)));
}
