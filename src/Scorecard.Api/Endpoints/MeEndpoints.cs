using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Identity;

namespace Scorecard.Api.Endpoints;

internal static class MeEndpoints
{
    public static void MapMe(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/me", async (IMediator mediator, CancellationToken ct) => (await mediator.Send(new GetMeQuery(), ct)).ToHttp())
            .RequireAuthorization()
            // The page asks this first: a 429 here would read as "not signed in" (B-33).
            .DisableRateLimiting()
            .WithTenancy(Tenancy.TenantImplicit);
}
