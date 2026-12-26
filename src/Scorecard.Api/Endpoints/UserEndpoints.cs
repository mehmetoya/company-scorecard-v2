using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Identity;
using Scorecard.Application.Quotes;
using Scorecard.Domain.Organizations;

namespace Scorecard.Api.Endpoints;

/// <summary>Spec 0010: the Owner manages the organization's users. A link's key leaves the API once, in the response that made it.</summary>
internal static class UserEndpoints
{
    public sealed record InviteBody(string? DisplayName, string? Email, Role? Role);

    public sealed record RoleBody(Role? Role);

    public static void MapUsers(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/users").RequireAuthorization();

        users.MapGet("", async (IMediator mediator, CancellationToken ct) => (await mediator.Send(new ListUsersQuery(), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantImplicit);

        users.MapPost("", async (InviteBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new InviteUserCommand(body.DisplayName, body.Email, body.Role), ct))
                .ToHttp(r => Results.Created((string?)null, r)))
            .WithTenancy(Tenancy.TenantImplicit);

        users.MapPost("/{id}/invitation", async (Guid id, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new RenewInvitationCommand(id), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        users.MapPost("/{id}/cancel-invitation", async (Guid id, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CancelInvitationCommand(id), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        users.MapPut("/{id}/role", async (Guid id, RoleBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new ChangeUserRoleCommand(id, body.Role), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        users.MapPost("/{id}/close", async (Guid id, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CloseUserCommand(id), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        users.MapPost("/{id}/reopen", async (Guid id, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new ReopenUserCommand(id), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        users.MapGet("/{id}/approval-links", async (Guid id, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new ListUserApprovalLinksQuery(id), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        users.MapPost("/{id}/password-link", async (Guid id, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CreatePasswordLinkCommand(id), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);
    }
}
