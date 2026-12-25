namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Failed sign-ins per e-mail (spec 0002, R-5). The key is the SHA-256 of the lower-case e-mail,
/// so the table holds no e-mail; it exists for unknown e-mails too. Identity store, not tenant data.
/// </summary>
public sealed class LoginThrottleEntry
{
    public string EmailHash { get; set; } = string.Empty;

    /// <summary>Attempts whose password was wrong.</summary>
    public int FailedCount { get; set; }

    /// <summary>Attempts whose password is still being checked (spec 0011, R-3): not failures, but they hold a slot.</summary>
    public int PendingCount { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
