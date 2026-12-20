namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Failed sign-ins per e-mail (spec 0002, R-5). The key is the SHA-256 of the lower-case e-mail,
/// so the table holds no e-mail; it exists for unknown e-mails too. Identity store, not tenant data.
/// </summary>
public sealed class LoginThrottleEntry
{
    public string EmailHash { get; set; } = string.Empty;

    public int FailedCount { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
