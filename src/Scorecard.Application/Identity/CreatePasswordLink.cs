using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010, R-5: a one-time password reset link for an active user, valid for 24 hours.</summary>
[AllowRoles(Role.Owner)]
public sealed record CreatePasswordLinkCommand(Guid Id) : ICommand<Result<UserLinkResult>>;

public sealed class CreatePasswordLinkCommandHandler(IUserAccounts users) : ICommandHandler<CreatePasswordLinkCommand, Result<UserLinkResult>>
{
    public async ValueTask<Result<UserLinkResult>> Handle(CreatePasswordLinkCommand command, CancellationToken cancellationToken) =>
        UserRules.ToLink(await users.ChangeAsync(command.Id, (user, _) => UserRules.CreatePasswordLink(user), cancellationToken).ConfigureAwait(false));
}
