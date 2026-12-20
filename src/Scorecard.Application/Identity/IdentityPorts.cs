using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

public sealed record AuthenticatedUser(Guid UserId, Guid TenantId, Role Role, string DisplayName);

public sealed record IssuedToken(string Value, DateTimeOffset ExpiresAt);

/// <summary>Credential check. Unknown e-mail and wrong password are indistinguishable (R-3).</summary>
public interface IIdentityService
{
    Task<AuthenticatedUser?> FindByCredentialsAsync(string email, string password, CancellationToken cancellationToken);
}

public interface IAccessTokenIssuer
{
    IssuedToken Issue(AuthenticatedUser user);
}

/// <summary>Refresh tokens: random, stored as a hash only, 14 days from sign-in, revoked on logout.</summary>
public interface IRefreshTokenStore
{
    Task<IssuedToken> CreateAsync(AuthenticatedUser user, CancellationToken cancellationToken);

    Task<AuthenticatedUser?> FindActiveAsync(string token, CancellationToken cancellationToken);

    Task RevokeAsync(string token, CancellationToken cancellationToken);
}
