using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

public sealed record MeResponse(Guid UserId, string DisplayName, Role Role, string OrganizationName);

[AllowRoles(Role.Owner, Role.Sales, Role.Finance, Role.Viewer)]
public sealed record GetMeQuery : IQuery<Result<MeResponse>>;

public interface IUserDirectory
{
    Task<string?> GetDisplayNameAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed class GetMeQueryHandler(ITenantContext caller, IUserDirectory users, ICurrentOrganization currentOrganization)
    : IQueryHandler<GetMeQuery, Result<MeResponse>>
{
    public async ValueTask<Result<MeResponse>> Handle(GetMeQuery query, CancellationToken cancellationToken)
    {
        var organization = await currentOrganization.GetAsync(cancellationToken).ConfigureAwait(false);
        var name = await users.GetDisplayNameAsync(caller.UserId, cancellationToken).ConfigureAwait(false);
        if (organization is null || name is null)
        {
            return Result<MeResponse>.Fail(new AppError(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı."));
        }

        return Result<MeResponse>.Ok(new MeResponse(caller.UserId, name, caller.Role, organization.Name));
    }
}
