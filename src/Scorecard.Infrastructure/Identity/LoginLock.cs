using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Lifts the sign-in lock when a user proves the account is theirs with a one-time link (spec 0010,
/// R-5). The row stays, only its failures and lock are cleared: a parallel attempt still finds it.
/// </summary>
internal sealed class LoginLock(ScorecardDbContext db, ILookupNormalizer normalizer)
{
    /// <summary>True when a lock was still running.</summary>
    public async Task<bool> ReleaseAsync(string email, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The same key as LoginThrottle.Key (Known trap, H-2); PasswordResetTests fails if they drift apart.
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizer.NormalizeEmail(email) ?? string.Empty)));
        var lifted = await db.LoginThrottle.Where(e => e.EmailHash == key && e.LockedUntil > now)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.FailedCount, 0).SetProperty(e => e.LockedUntil, (DateTimeOffset?)null).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);
        await db.LoginThrottle.Where(e => e.EmailHash == key && e.LockedUntil == null && e.FailedCount > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.FailedCount, 0).SetProperty(e => e.UpdatedAt, now), cancellationToken)
            .ConfigureAwait(false);
        return lifted == 1;
    }
}
