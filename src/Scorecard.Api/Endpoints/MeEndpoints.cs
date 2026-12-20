using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Identity;

namespace Scorecard.Api.Endpoints;

internal static class MeEndpoints
{
    public static void MapMe(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/me", async (IMediator mediator, CancellationToken ct) => (await mediator.Send(new GetMeQuery(), ct)).ToHttp())
            .RequireAuthorization()
            .WithTenancy(Tenancy.TenantImplicit);
}
