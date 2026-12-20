using FluentValidation;
using Mediator;
using Scorecard.Application.Common;

namespace Scorecard.Application.Identity;

public sealed record SignInResult(IssuedToken AccessToken, IssuedToken RefreshToken);

[AllowAnonymousMessage]
public sealed record LoginCommand(string Email, string Password) : ICommand<Result<SignInResult>>;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(c => c.Email).NotEmpty().MaximumLength(256);
        RuleFor(c => c.Password).NotEmpty().MaximumLength(512);
    }
}

public sealed class LoginCommandHandler(IIdentityService identity, IAccessTokenIssuer accessTokens, IRefreshTokenStore refreshTokens)
    : ICommandHandler<LoginCommand, Result<SignInResult>>
{
    public static readonly AppError InvalidCredentials = new(ErrorKind.Unauthorized, "invalid_credentials", "E-posta veya parola hatalı.");

    public async ValueTask<Result<SignInResult>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByCredentialsAsync(command.Email.Trim().ToLowerInvariant(), command.Password, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Result<SignInResult>.Fail(InvalidCredentials);
        }

        var refresh = await refreshTokens.CreateAsync(user, cancellationToken).ConfigureAwait(false);
        return Result<SignInResult>.Ok(new SignInResult(accessTokens.Issue(user), refresh));
    }
}
