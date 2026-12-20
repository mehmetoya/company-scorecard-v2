namespace Scorecard.Infrastructure.Identity;

/// <summary>Only the SHA-256 of the token is stored; the token itself lives in the HttpOnly cookie.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid TenantId { get; set; }

    /// <summary>All tokens of one sign-in share it; reuse detection revokes the family.</summary>
    public Guid FamilyId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The family's absolute end (sign-in + 14 days), copied on rotation, never extended.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>When this token was exchanged for the next one; set once.</summary>
    public DateTimeOffset? RotatedAt { get; set; }

    public Guid? ReplacedById { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }
}
