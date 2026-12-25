using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Jobs;

namespace Scorecard.Api.Endpoints;

/// <summary>Spec 0006 R-7: every job's revenue lines, by what is overdue, due, upcoming or collected.</summary>
internal static class CollectionEndpoints
{
    public static void MapCollections(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/collections", async (string? view, IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                var selected = view?.ToUpperInvariant() switch
                {
                    "THISMONTH" => CollectionView.ThisMonth,
                    "UPCOMING" => CollectionView.Upcoming,
                    "COLLECTED" => CollectionView.Collected,
                    _ => CollectionView.Overdue,
                };
                return (await mediator.Send(new ListCollectionsQuery(selected), ct)).ToHttp();
            })
            .RequireAuthorization()
            .WithTenancy(Tenancy.TenantImplicit);
    }
}
