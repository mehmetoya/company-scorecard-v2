using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>A user as the Owner's list shows it; the link fields are set only while an invitation waits.</summary>
public sealed record UserAccount(Guid Id, string DisplayName, string Email, Role Role, UserStatus Status, DateTimeOffset? LinkExpiresAt, bool LinkExpired);

/// <summary>A one-time link's key, returned once and never stored in the clear (spec 0010, R-7).</summary>
public sealed record UserLinkResult(UserAccount User, string Key, DateTimeOffset ExpiresAt);

/// <summary>What a management command decided for one user: a refusal, nothing to do, or a change.</summary>
public sealed record UserDecision(AppError? Refusal, string? EventType)
{
    public static readonly UserDecision Unchanged = new(null, null);

    public Role? NewRole { get; init; }

    /// <summary>True closes, false opens again, null leaves it.</summary>
    public bool? Closed { get; init; }

    /// <summary>Issue a new one-time link with this lifetime; the previous one stops working.</summary>
    public TimeSpan? NewLink { get; init; }

    /// <summary>Revoke every refresh token of the user (R-6).</summary>
    public bool EndSessions { get; init; }

    /// <summary>Delete the user, so the e-mail is free again. Only for an invitation nobody used (B-33).</summary>
    public bool Remove { get; init; }

    public static UserDecision Refuse(AppError error) => new(error, null);
}

/// <summary>The user after a change, with the key of the link the change issued, if any.</summary>
public sealed record UserChange(UserAccount User, string? Key, DateTimeOffset? ExpiresAt);

/// <summary>
/// Users of the caller's organization (spec 0010). Every write runs alone in its organization, asks
/// the database whether the caller is still an active Owner, and writes the change, its event and
/// the session revocation together or not at all.
/// </summary>
public interface IUserAccounts
{
    Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken);

    Task<Result<UserChange>> InviteAsync(string displayName, string email, Role role, TimeSpan linkLifetime, CancellationToken cancellationToken);

    /// <param name="decide">Gets the user and the number of other active Owners; both are current and cannot change until the write is done.</param>
    Task<Result<UserChange>> ChangeAsync(Guid id, Func<UserAccount, int, UserDecision> decide, CancellationToken cancellationToken);
}

public enum LinkPurpose
{
    Invitation = 1,
    PasswordReset = 2,
}

/// <summary>What the holder of a valid link sees before choosing a password (S-4).</summary>
public sealed record LinkView(LinkPurpose Purpose, string Email, string OrganizationName, string InvitedBy, Role Role);

/// <summary>One-time links, found by their key's hash only. Unknown, expired and used are one answer (R-7).</summary>
public interface IUserLinks
{
    Task<LinkView?> OpenAsync(string key, CancellationToken cancellationToken);

    /// <summary>Uses the link: sets the password, ends every session and lifts the sign-in lock. False when the link is not valid.</summary>
    Task<bool> SetPasswordAsync(string key, string password, CancellationToken cancellationToken);
}
