using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.ReadModels;

internal sealed class CurrentOrganization(ScorecardDbContext db) : ICurrentOrganization
{
    // The tenant filter alone scopes this: no tenant id is passed, none can be forged.
    public Task<Organization?> GetAsync(CancellationToken cancellationToken) =>
        db.Organizations.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
}
