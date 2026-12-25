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
        RuleFor(c => c.Email).NotEmpty().MaximumLength(256).Must(IsUsable).WithMessage("E-posta geçersiz.");
        RuleFor(c => c.Password).NotEmpty().MaximumLength(512);
    }

    /// <summary>
    /// No control character inside the e-mail: PostgreSQL refuses U+0000, and the failure would come
    /// after an attempt was reserved. U+FFFE cannot be normalized (review round 1, L-3).
    /// </summary>
    internal static bool IsUsable(string? email) =>
        email is null || !email.Trim().Any(c => char.IsControl(c) || c == '\uFFFE');
}

public sealed class LoginCommandHandler(
    IIdentityService identity,
    IAccessTokenIssuer accessTokens,
    IRefreshTokenStore refreshTokens,
    ILoginThrottle throttle,
    ISecurityEvents events,
    LoginProtectionOptions protection)
    : ICommandHandler<LoginCommand, Result<SignInResult>>
{
    public static readonly AppError InvalidCredentials = new(ErrorKind.Unauthorized, "invalid_credentials", "E-posta veya parola hatalı.");

    /// <summary>Not a lock (spec 0011, R-3): the attempts in flight for this e-mail did not finish in time.</summary>
    public static readonly AppError LoginBusy = new(ErrorKind.Conflict, "login_busy", "Giriş şu an yapılamadı. Biraz sonra tekrar deneyin.");

    public async ValueTask<Result<SignInResult>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var email = command.Email.Trim().ToLowerInvariant();

        // Spec 0002, R-5: the attempt is reserved before the password is checked, the same way for
        // every e-mail, so neither the answer nor the work done tells whether the account exists.
        var state = await throttle.BeginAttemptAsync(email, cancellationToken).ConfigureAwait(false);
        if (state == LockState.Locked)
        {
            return Result<SignInResult>.Fail(AccountLocked());
        }

        if (state == LockState.Busy)
        {
            return Result<SignInResult>.Fail(LoginBusy);
        }

        // The attempt is reserved: from here on it must close (failure or success) even if the
        // client hangs up, or the reservation stays behind (review round 2, H-1; Known trap).
        var closing = CancellationToken.None;
        if (state == LockState.JustUnlocked)
        {
            await RecordAsync(SecurityEventKind.AccountUnlocked, email, closing).ConfigureAwait(false);
        }

        var user = await identity.FindByCredentialsAsync(email, command.Password, closing).ConfigureAwait(false);
        if (user is null)
        {
            if (await throttle.RecordFailureAsync(email, closing).ConfigureAwait(false))
            {
                await RecordAsync(SecurityEventKind.AccountLocked, email, closing).ConfigureAwait(false);
            }

            return Result<SignInResult>.Fail(InvalidCredentials);
        }

        await throttle.RecordSuccessAsync(email, closing).ConfigureAwait(false);
        var refresh = await refreshTokens.CreateAsync(user, cancellationToken).ConfigureAwait(false);
        return refresh is null
            ? Result<SignInResult>.Fail(InvalidCredentials)
            : Result<SignInResult>.Ok(new SignInResult(accessTokens.Issue(user), refresh));
    }

    private AppError AccountLocked() =>
        new(ErrorKind.Unauthorized, "account_locked", $"Çok fazla hatalı deneme. {(int)Math.Ceiling(protection.LockoutDuration.TotalMinutes)} dakika sonra tekrar deneyin.");

    private async Task RecordAsync(SecurityEventKind kind, string email, CancellationToken cancellationToken)
    {
        var owner = await identity.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false);
        events.Record(kind, owner?.TenantId, owner?.UserId);
    }
}
