using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <param name="SessionStamp">Changes when the user's sessions end; a session is only opened while it still matches (spec 0010, R-6).</param>
public sealed record AuthenticatedUser(Guid UserId, Guid TenantId, Role Role, string DisplayName, string SessionStamp);

public sealed record IssuedToken(string Value, DateTimeOffset ExpiresAt);

/// <summary>A refresh token and the family (one sign-in) it belongs to; the access token names the same family (B-39).</summary>
public sealed record RefreshGrant(IssuedToken Token, Guid FamilyId);

/// <summary>Credential check. Unknown e-mail and wrong password are indistinguishable (R-3).</summary>
public interface IIdentityService
{
    Task<AuthenticatedUser?> FindByCredentialsAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>For security events only: who owns an e-mail, if anyone.</summary>
    Task<AuthenticatedUser?> FindByEmailAsync(string email, CancellationToken cancellationToken);
}

public interface IAccessTokenIssuer
{
    IssuedToken Issue(AuthenticatedUser user, Guid familyId);
}

/// <summary>
/// Refresh tokens: random, stored as a hash only. One sign-in is one family (chain): every refresh
/// rotates the token, the family ends 14 days after sign-in (refresh never extends it), and a used
/// token seen again after the grace window revokes the whole family (spec 0002, R-1…R-4).
/// </summary>
public interface IRefreshTokenStore
{
    /// <summary>Null when the user was closed or changed role or password since the credentials were checked.</summary>
    Task<RefreshGrant?> CreateAsync(AuthenticatedUser user, CancellationToken cancellationToken);

    Task<RotationResult> RotateAsync(string token, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(string token, CancellationToken cancellationToken);
}

public enum RotationStatus
{
    Rotated,
    Expired,
    ReuseDetected,
}

/// <summary><see cref="User"/> is set for Rotated and ReuseDetected; <see cref="Grant"/> only for Rotated.</summary>
public sealed record RotationResult(RotationStatus Status, AuthenticatedUser? User, RefreshGrant? Grant)
{
    public static readonly RotationResult Expired = new(RotationStatus.Expired, null, null);
}

public enum LockState
{
    Open,
    Locked,
    JustUnlocked,

    /// <summary>Not locked, but every allowed attempt is still being checked: ask again later.</summary>
    Busy,
}

/// <summary>
/// Failed sign-ins counted per e-mail, whether or not an account has it, so the lock never tells
/// which e-mails exist (spec 0002, R-5). The key is the e-mail as Identity normalizes it, so every
/// spelling that reaches the account shares one counter. Each attempt is reserved atomically before
/// the password is checked: parallel requests cannot get more than the allowed guesses. An attempt
/// that is still open holds its slot but is not a failure (spec 0011, R-3).
/// </summary>
public interface ILoginThrottle
{
    /// <summary>
    /// Reserves one attempt (Open, JustUnlocked) or refuses it (Locked, Busy). A reserved attempt must
    /// be closed with <see cref="RecordFailureAsync"/> or <see cref="RecordSuccessAsync"/>.
    /// </summary>
    Task<LockState> BeginAttemptAsync(string email, CancellationToken cancellationToken);

    /// <summary>The reserved attempt failed. Returns true when this failure locked the e-mail.</summary>
    Task<bool> RecordFailureAsync(string email, CancellationToken cancellationToken);

    /// <summary>The reserved attempt succeeded: the failures are forgotten, other open attempts keep their slots.</summary>
    Task RecordSuccessAsync(string email, CancellationToken cancellationToken);
}

/// <summary>Thresholds from configuration (section <c>Auth</c>); starting values: docs/security.md.</summary>
public sealed class LoginProtectionOptions
{
    public const string Section = "Auth";

    public int MaxFailedAttempts { get; set; } = 5;

    public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How long a sign-in waits for a slot while other attempts for the same e-mail are being checked.</summary>
    public TimeSpan AttemptWait { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How often dead refresh tokens and old counters are removed; zero or less: never.</summary>
    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromDays(1);

    public TimeSpan ReuseGrace { get; set; } = TimeSpan.FromSeconds(30);

    public int LoginPermitLimit { get; set; } = 10;

    public TimeSpan LoginWindow { get; set; } = TimeSpan.FromMinutes(1);
}
