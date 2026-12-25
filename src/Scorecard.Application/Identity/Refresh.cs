using Mediator;
using Scorecard.Application.Common;

namespace Scorecard.Application.Identity;

public sealed record RefreshResult(IssuedToken AccessToken, IssuedToken RefreshToken);

[AllowAnonymousMessage]
public sealed record RefreshCommand(string? RefreshToken) : ICommand<Result<RefreshResult>>;

public sealed class RefreshCommandHandler(IRefreshTokenStore refreshTokens, IAccessTokenIssuer accessTokens, ISecurityEvents events)
    : ICommandHandler<RefreshCommand, Result<RefreshResult>>
{
    public static readonly AppError SessionExpired = new(ErrorKind.Unauthorized, "session_expired", "Oturumunuzun süresi doldu, tekrar giriş yapın.");

    public async ValueTask<Result<RefreshResult>> Handle(RefreshCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(command.RefreshToken))
        {
            return Result<RefreshResult>.Fail(SessionExpired);
        }

        var rotation = await refreshTokens.RotateAsync(command.RefreshToken, cancellationToken).ConfigureAwait(false);
        switch (rotation.Status)
        {
            case RotationStatus.Rotated when rotation.User is not null && rotation.Grant is not null:
                return Result<RefreshResult>.Ok(new RefreshResult(accessTokens.Issue(rotation.User, rotation.Grant.FamilyId), rotation.Grant.Token));
            case RotationStatus.ReuseDetected:
                events.Record(SecurityEventKind.RefreshReuseDetected, rotation.User?.TenantId, rotation.User?.UserId);
                return Result<RefreshResult>.Fail(SessionExpired);
            default:
                return Result<RefreshResult>.Fail(SessionExpired);
        }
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
            // Sign-out ends the whole chain of this sign-in; other sign-ins stay (spec 0002, R-2).
            await refreshTokens.RevokeFamilyAsync(command.RefreshToken, cancellationToken).ConfigureAwait(false);
        }

        return Result<bool>.Ok(true);
    }
}
