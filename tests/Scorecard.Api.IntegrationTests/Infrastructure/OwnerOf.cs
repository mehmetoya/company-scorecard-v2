using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

/// <summary>One tenant's own view of the database, for what the API does not offer.</summary>
internal sealed class OwnerOf(Guid tenantId) : ITenantContext
{
    public bool IsAuthenticated => true;

    public Guid UserId => Guid.Empty;

    public Guid TenantId => tenantId;

    public Role Role => Role.Owner;
}
