namespace Scorecard.Application.Common;

/// <summary>
/// Whether the caller's access token is older than the moment all sessions of the user last ended
/// together: a role change, closing the account or a new password. The token outlives that by up to
/// 15 minutes; a write that must not be made after it compares this with the database (spec 0010,
/// plan R-20). The value is the same for every session of the user: signing out of one session, or
/// a detected refresh reuse, does not change it (B-39).
/// </summary>
public interface ICallerSession
{
    /// <summary>Null when the token does not say; that never matches.</summary>
    string? SessionHash { get; }
}
