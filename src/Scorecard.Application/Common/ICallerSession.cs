namespace Scorecard.Application.Common;

/// <summary>
/// The session the caller's access token came from. The token outlives the session's end by up to 15
/// minutes; a write that must not be made after it compares both values with the database (spec 0010,
/// plan R-20).
/// </summary>
public interface ICallerSession
{
    /// <summary>
    /// Changes when all sessions of the user end together: a role change, closing the account or a new
    /// password. Null when the token does not say; that never matches.
    /// </summary>
    string? SessionHash { get; }

    /// <summary>The one sign-in: it ends alone with a sign-out or a detected refresh reuse (B-39). Null as above.</summary>
    Guid? FamilyId { get; }
}
