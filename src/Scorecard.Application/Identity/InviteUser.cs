using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010, R-2: a new user without a password and the invitation link's key, shown once.</summary>
[AllowRoles(Role.Owner)]
public sealed record InviteUserCommand(string? DisplayName, string? Email, Role? NewRole) : ICommand<Result<UserLinkResult>>;

public sealed class InviteUserCommandValidator : AbstractValidator<InviteUserCommand>
{
    public InviteUserCommandValidator()
    {
        RuleFor(c => c.DisplayName).Cascade(CascadeMode.Stop)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Ad soyad girin.")
            .Must(n => n!.Trim().Length <= UserRules.NameMaxLength).WithMessage("Ad soyad en çok 200 karakter olabilir.")
            .Must(n => LoginCommandValidator.IsUsable(n)).WithMessage("Ad soyad geçersiz bir karakter içeriyor.")
            .OverridePropertyName("displayName");
        RuleFor(c => c.Email).Cascade(CascadeMode.Stop)
            .Must(e => !string.IsNullOrWhiteSpace(e)).WithMessage("E-posta girin.")
            .Must(e => e!.Trim().Length <= UserRules.EmailMaxLength && UserRules.LooksLikeEmail(e) && LoginCommandValidator.IsUsable(e)).WithMessage("Geçerli bir e-posta girin.")
            .OverridePropertyName("email");
        UserRules.RoleField(this, c => c.NewRole);
    }
}

public sealed class InviteUserCommandHandler(IUserAccounts users) : ICommandHandler<InviteUserCommand, Result<UserLinkResult>>
{
    public async ValueTask<Result<UserLinkResult>> Handle(InviteUserCommand command, CancellationToken cancellationToken) =>
        UserRules.ToLink(await users.InviteAsync(command.DisplayName!.Trim(), UserRules.EmailOf(command.Email!), command.NewRole!.Value, UserRules.InvitationLifetime, cancellationToken).ConfigureAwait(false));
}
