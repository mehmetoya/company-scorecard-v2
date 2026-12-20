using Mediator;
using Scorecard.Application.Common;

namespace Scorecard.Application.Identity;

[AllowAnonymousMessage]
public sealed record RefreshCommand(string? RefreshToken) : ICommand<Result<IssuedToken>>;

public sealed class RefreshCommandHandler(IRefreshTokenStore refreshTokens, IAccessTokenIssuer accessTokens)
    : ICommandHandler<RefreshCommand, Result<IssuedToken>>
{
    public static readonly AppError SessionExpired = new(ErrorKind.Unauthorized, "session_expired", "Oturumunuzun süresi doldu, tekrar giriş yapın.");

    public async ValueTask<Result<IssuedToken>> Handle(RefreshCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return Result<IssuedToken>.Fail(SessionExpired);
        }

        var user = await refreshTokens.FindActiveAsync(command.RefreshToken, cancellationToken).ConfigureAwait(false);
        return user is null ? Result<IssuedToken>.Fail(SessionExpired) : Result<IssuedToken>.Ok(accessTokens.Issue(user));
    }
}

[AllowAnonymousMessage]
public sealed record LogoutCommand(string? RefreshToken) : ICommand<Result<bool>>;

public sealed class LogoutCommandHandler(IRefreshTokenStore refreshTokens) : ICommandHandler<LogoutCommand, Result<bool>>
{
    public async ValueTask<Result<bool>> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(command.RefreshToken))
        {
            await refreshTokens.RevokeAsync(command.RefreshToken, cancellationToken).ConfigureAwait(false);
        }

        return Result<bool>.Ok(true);
    }
}
