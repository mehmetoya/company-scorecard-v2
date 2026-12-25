using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010, R-4: opens a closed user again; one who never set a password waits for an invitation again.</summary>
[AllowRoles(Role.Owner)]
public sealed record ReopenUserCommand(Guid Id) : ICommand<Result<UserAccount>>;

public sealed class ReopenUserCommandHandler(IUserAccounts users) : ICommandHandler<ReopenUserCommand, Result<UserAccount>>
{
    public async ValueTask<Result<UserAccount>> Handle(ReopenUserCommand command, CancellationToken cancellationToken) =>
        UserRules.ToUser(await users.ChangeAsync(command.Id, (user, _) => UserRules.Reopen(user), cancellationToken).ConfigureAwait(false));
}
