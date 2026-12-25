using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Scorecard;

namespace Scorecard.Api.Endpoints;

internal static class ScorecardEndpoints
{
    public static void MapScorecard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/scorecard", async (IMediator mediator, CancellationToken ct) => (await mediator.Send(new GetScorecardQuery(), ct)).ToHttp())
            .RequireAuthorization()
            .WithTenancy(Tenancy.TenantImplicit);

        // Spec 0008, R-5.
        app.MapGet("/api/scorecard/projection", async (IMediator mediator, CancellationToken ct) => (await mediator.Send(new GetProjectionQuery(), ct)).ToHttp())
            .RequireAuthorization()
            .WithTenancy(Tenancy.TenantImplicit);
    }
}
