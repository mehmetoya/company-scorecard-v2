using Microsoft.AspNetCore.Identity;
using Scorecard.Application.Identity;

namespace Scorecard.Infrastructure.Identity;

internal sealed class IdentityService(UserManager<AppUser> users) : IIdentityService
{
    public async Task<AuthenticatedUser?> FindByCredentialsAsync(string email, string password, CancellationToken cancellationToken)
    {
        // UserManager normalizes the e-mail (upper invariant): the lookup is case-insensitive (R-2).
        var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
        if (user is null || !await users.CheckPasswordAsync(user, password).ConfigureAwait(false))
        {
            return null;
        }

        return new AuthenticatedUser(user.Id, user.TenantId, user.Role, user.DisplayName);
    }
}
