using FluentValidation;
using Mediator;
using Scorecard.Application.Common;

namespace Scorecard.Application.Identity;

/// <summary>
/// Spec 0010, R-3 and R-5: the link's holder chooses a password. The length is checked before the
/// link, so a refused password neither uses the link nor tells whether it is valid.
/// </summary>
[AllowAnonymousMessage]
public sealed record SetPasswordCommand(string? Key, string? Password) : ICommand<Result<bool>>;

public sealed class SetPasswordCommandValidator : AbstractValidator<SetPasswordCommand>
{
    public SetPasswordCommandValidator() =>
        RuleFor(c => c.Password)
            .Must(p => (p ?? string.Empty).Length >= UserRules.PasswordMinLength).WithMessage("Parola en az 10 karakter olmalı.")
            .Must(p => (p ?? string.Empty).Length <= UserRules.PasswordMaxLength).WithMessage("Parola en çok 512 karakter olabilir.")
            .OverridePropertyName("password");
}

public sealed class SetPasswordCommandHandler(IUserLinks links) : ICommandHandler<SetPasswordCommand, Result<bool>>
{
    public async ValueTask<Result<bool>> Handle(SetPasswordCommand command, CancellationToken cancellationToken) =>
        await links.SetPasswordAsync(command.Key ?? string.Empty, command.Password!, cancellationToken).ConfigureAwait(false)
            ? Result<bool>.Ok(true)
            : Result<bool>.Fail(UserRules.LinkInvalid);
}
