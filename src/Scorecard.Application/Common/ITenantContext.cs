using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Common;

/// <summary>Who is calling, resolved from the access token's claims only (docs/security.md, tenant resolution).</summary>
public interface ITenantContext
{
    bool IsAuthenticated { get; }

    Guid UserId { get; }

    /// <summary>Guid.Empty when unauthenticated: the persistence filter then matches nothing.</summary>
    Guid TenantId { get; }

    Role Role { get; }
}
