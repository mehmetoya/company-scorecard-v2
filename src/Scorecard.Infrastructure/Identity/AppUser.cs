using Microsoft.AspNetCore.Identity;
using Scorecard.Domain.Organizations;

namespace Scorecard.Infrastructure.Identity;

/// <summary>A sign-in identity. One e-mail = one user = one organization (spec 0001, R-2).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public Guid TenantId { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public Role Role { get; set; }
}
