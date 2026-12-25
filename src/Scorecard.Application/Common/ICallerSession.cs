namespace Scorecard.Application.Common;

/// <summary>
/// Which session the caller's access token belongs to. The token outlives its session by up to 15
/// minutes; a write that must not be made from an ended session compares this with the database
/// (spec 0010, plan R-20).
/// </summary>
public interface ICallerSession
{
    /// <summary>Null when the token does not say; that never matches.</summary>
    string? SessionHash { get; }
}
