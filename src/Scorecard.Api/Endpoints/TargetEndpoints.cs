using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Targets;

namespace Scorecard.Api.Endpoints;

internal static class TargetEndpoints
{
    public sealed record TargetsBody(int? Year, uint? Version, IReadOnlyList<string?>? Months, IReadOnlyList<string?>? Quarters);

    public static void MapTargets(this IEndpointRouteBuilder app)
    {
        var targets = app.MapGroup("/api/targets").RequireAuthorization();

        targets.MapGet("", async (int? year, IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await mediator.Send(new GetTargetsQuery(year), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantImplicit);

        targets.MapPut("", async (TargetsBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new SaveTargetsCommand(body.Year, body.Version, body.Months, body.Quarters), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantImplicit);
    }
}
