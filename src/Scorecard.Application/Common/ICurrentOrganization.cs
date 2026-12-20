using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Common;

/// <summary>The caller's own organization, found through the tenant filter only; null if none.</summary>
public interface ICurrentOrganization
{
    Task<Organization?> GetAsync(CancellationToken cancellationToken);
}
