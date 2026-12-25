using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010, R-4, R-6: a new role ends the user's sessions; the last active Owner stays an Owner.</summary>
[AllowRoles(Role.Owner)]
public sealed record ChangeUserRoleCommand(Guid Id, Role? NewRole) : ICommand<Result<UserAccount>>;

public sealed class ChangeUserRoleCommandValidator : AbstractValidator<ChangeUserRoleCommand>
{
    public ChangeUserRoleCommandValidator() => UserRules.RoleField(this, c => c.NewRole);
}

public sealed class ChangeUserRoleCommandHandler(IUserAccounts users) : ICommandHandler<ChangeUserRoleCommand, Result<UserAccount>>
{
    public async ValueTask<Result<UserAccount>> Handle(ChangeUserRoleCommand command, CancellationToken cancellationToken) =>
        UserRules.ToUser(await users.ChangeAsync(command.Id, (user, owners) => UserRules.ChangeRole(user, owners, command.NewRole!.Value), cancellationToken).ConfigureAwait(false));
}
