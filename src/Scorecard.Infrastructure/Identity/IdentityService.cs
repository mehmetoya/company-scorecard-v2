using Microsoft.AspNetCore.Identity;
using Scorecard.Application.Identity;

namespace Scorecard.Infrastructure.Identity;

internal sealed class IdentityService(UserManager<AppUser> users) : IIdentityService
{
    private static readonly AppUser DummyUser = new();
    private static string? dummyHash;

    public async Task<AuthenticatedUser?> FindByCredentialsAsync(string email, string password, CancellationToken cancellationToken)
    {
        // UserManager normalizes the e-mail (upper invariant): the lookup is case-insensitive (R-2).
        var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
        if (user is null)
        {
            // R-3: an unknown e-mail costs the same hash work as a wrong password, so timing
            // does not tell which one was wrong.
            dummyHash ??= users.PasswordHasher.HashPassword(DummyUser, "anew-dummy-password-0001");
            _ = users.PasswordHasher.VerifyHashedPassword(DummyUser, dummyHash, password);
            return null;
        }

        if (!await users.CheckPasswordAsync(user, password).ConfigureAwait(false))
        {
            return null;
        }

        return new AuthenticatedUser(user.Id, user.TenantId, user.Role, user.DisplayName);
    }

    public async Task<AuthenticatedUser?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
        return user is null ? null : new AuthenticatedUser(user.Id, user.TenantId, user.Role, user.DisplayName);
    }
}
