using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

internal sealed class UserDirectory(ScorecardDbContext db, ITenantContext caller) : IUserDirectory
{
    public Task<string?> GetDisplayNameAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.Where(u => u.Id == userId && u.TenantId == caller.TenantId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);
}
