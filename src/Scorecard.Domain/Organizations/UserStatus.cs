namespace Scorecard.Domain.Organizations;

/// <summary>Where a user of an organization stands (spec 0010, R-1). Only an active user signs in.</summary>
public enum UserStatus
{
    Active = 1,

    /// <summary>Invited, no password yet ("Davet bekliyor").</summary>
    Invited = 2,

    Closed = 3,
}
