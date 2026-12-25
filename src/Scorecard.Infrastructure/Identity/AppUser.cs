using Microsoft.AspNetCore.Identity;
using Scorecard.Domain.Organizations;

namespace Scorecard.Infrastructure.Identity;

/// <summary>A sign-in identity. One e-mail = one user = one organization (spec 0001, R-2).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public Guid TenantId { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public Role Role { get; set; }

    /// <summary>Set while the account is closed (spec 0010, R-4).</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>
    /// SHA-256 of the one open link's key: an invitation while the user has no password, a password
    /// reset afterwards. A new link replaces it; use, closing and expiry end it (spec 0010, R-2, R-5).
    /// </summary>
    public string? LinkKeyHash { get; set; }

    public DateTimeOffset? LinkExpiresAt { get; set; }

    public Guid? LinkCreatedByUserId { get; set; }

    public UserStatus Status =>
        ClosedAt is not null ? UserStatus.Closed : PasswordHash is null ? UserStatus.Invited : UserStatus.Active;
}
