using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Application.Quotes;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>Users are read by id and always together with the caller's tenant (docs/architecture.md, rule 4).</summary>
internal sealed class UserDirectory(ScorecardDbContext db, ITenantContext caller) : IUserDirectory, IQuoteUsers
{
    public Task<string?> GetDisplayNameAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.Where(u => u.Id == userId && u.TenantId == caller.TenantId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var tenantId = caller.TenantId;
        return await db.Users.Where(u => userIds.Contains(u.Id) && u.TenantId == tenantId)
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Role?> RoleOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        var tenantId = caller.TenantId;

        // Only an active user takes over a quote (spec 0010, R-12 of its plan): not a closed or invited one.
        var roles = await db.Users.Where(u => u.Id == userId && u.TenantId == tenantId && u.ClosedAt == null && u.PasswordHash != null).Select(u => u.Role).ToListAsync(cancellationToken).ConfigureAwait(false);
        return roles.Count == 1 ? roles[0] : null;
    }
}
