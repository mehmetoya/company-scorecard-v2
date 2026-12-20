namespace Scorecard.Application.Identity;

public enum SecurityEventKind
{
    AccountLocked,
    AccountUnlocked,
    RefreshReuseDetected,
}

/// <summary>
/// The one place security events are recorded (spec 0002, R-8): time, organization, user (when an
/// account exists) and kind. Never a password, a token or a full e-mail (docs/security.md).
/// </summary>
public interface ISecurityEvents
{
    void Record(SecurityEventKind kind, Guid? tenantId, Guid? userId);
}
