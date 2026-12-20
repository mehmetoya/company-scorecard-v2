using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

internal sealed class LoginThrottle(ScorecardDbContext db, LoginProtectionOptions options, TimeProvider clock) : ILoginThrottle
{
    public async Task<LockState> CheckAsync(string email, CancellationToken cancellationToken)
    {
        var entry = await db.LoginThrottle.FindAsync([Hash(email)], cancellationToken).ConfigureAwait(false);
        if (entry?.LockedUntil is not { } until)
        {
            return LockState.Open;
        }

        var now = clock.GetUtcNow();
        if (until > now)
        {
            return LockState.Locked;
        }

        // The lock ran out: the next attempt starts a fresh count.
        entry.FailedCount = 0;
        entry.LockedUntil = null;
        entry.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LockState.JustUnlocked;
    }

    public async Task<bool> RecordFailureAsync(string email, CancellationToken cancellationToken)
    {
        try
        {
            return await IncrementAsync(Hash(email), cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Two first failures raced to insert the row: count again against the row that won.
            db.ChangeTracker.Clear();
            return await IncrementAsync(Hash(email), cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task RecordSuccessAsync(string email, CancellationToken cancellationToken)
    {
        var entry = await db.LoginThrottle.FindAsync([Hash(email)], cancellationToken).ConfigureAwait(false);
        if (entry is not null)
        {
            db.LoginThrottle.Remove(entry);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> IncrementAsync(string hash, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var entry = await db.LoginThrottle.FindAsync([hash], cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            entry = new LoginThrottleEntry { EmailHash = hash };
            db.LoginThrottle.Add(entry);
        }

        entry.FailedCount++;
        entry.UpdatedAt = now;
        var locks = entry.FailedCount >= options.MaxFailedAttempts && entry.LockedUntil is null;
        if (locks)
        {
            entry.LockedUntil = now.Add(options.LockoutDuration);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return locks;
    }

    private static string Hash(string email) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(email)));
}
