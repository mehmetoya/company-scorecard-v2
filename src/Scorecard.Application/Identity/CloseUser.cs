using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010, R-4, R-6: a closed user cannot sign in and every session ends; the last active Owner stays.</summary>
[AllowRoles(Role.Owner)]
public sealed record CloseUserCommand(Guid Id) : ICommand<Result<UserAccount>>;

public sealed class CloseUserCommandHandler(IUserAccounts users) : ICommandHandler<CloseUserCommand, Result<UserAccount>>
{
    public async ValueTask<Result<UserAccount>> Handle(CloseUserCommand command, CancellationToken cancellationToken) =>
        UserRules.ToUser(await users.ChangeAsync(command.Id, UserRules.Close, cancellationToken).ConfigureAwait(false));
}
