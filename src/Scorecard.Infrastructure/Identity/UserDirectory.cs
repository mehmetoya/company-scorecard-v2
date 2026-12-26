using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Application.Quotes;
using Scorecard.Application.Targets;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Users are read by id, by role for the assignee list, or by e-mail for an import, and always together with the caller's
/// tenant: this table has no query filter (docs/architecture.md, rule 4).
/// </summary>
internal sealed class UserDirectory(ScorecardDbContext db, ITenantContext caller) : IUserDirectory, IQuoteUsers, ITargetUsers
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
        var roles = await ActiveUsers(caller.TenantId).Where(u => u.Id == userId).Select(u => u.Role).ToListAsync(cancellationToken).ConfigureAwait(false);
        return roles.Count == 1 ? roles[0] : null;
    }

    public async Task<IReadOnlyList<Assignee>> AssignableAsync(CancellationToken cancellationToken)
    {
        return await ActiveUsers(caller.TenantId).Where(u => u.Role == Role.Owner || u.Role == Role.Sales)
            .Select(u => new Assignee(u.Id, u.DisplayName, u.Role))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The same users by their normalized e-mail, for the rows of an import (spec 0012, R-8).</summary>
    public async Task<IReadOnlyDictionary<string, Guid>> AssignableByEmailAsync(IReadOnlyCollection<string> emails, CancellationToken cancellationToken)
    {
        return await ActiveUsers(caller.TenantId).Where(u => (u.Role == Role.Owner || u.Role == Role.Sales) && emails.Contains(u.NormalizedEmail!))
            .ToDictionaryAsync(u => u.NormalizedEmail!, u => u.Id, StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The caller's e-mail as accounts compare it, for the rows of an import (B-49).</summary>
    public async Task<string> OwnNormalizedEmailAsync(CancellationToken cancellationToken)
    {
        var (userId, tenantId) = (caller.UserId, caller.TenantId);
        return await db.Users.Where(u => u.Id == userId && u.TenantId == tenantId).Select(u => u.NormalizedEmail!).SingleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Only an active user takes over a quote, not a closed or invited one (spec 0010, R-12 of its plan).</summary>
    private IQueryable<AppUser> ActiveUsers(Guid tenantId) =>
        db.Users.Where(u => u.TenantId == tenantId && u.ClosedAt == null && u.PasswordHash != null);
}
