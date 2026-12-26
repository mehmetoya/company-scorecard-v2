using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Common;
using Scorecard.Application.Quotes;
using Scorecard.Domain.Quotes;

namespace Scorecard.Api.Endpoints;

internal static class QuoteEndpoints
{
    public sealed record QuoteBody(uint? Version, Guid? CustomerId, string? Title, string? Amount, DateOnly? ValidUntil, string? ScopeNote);

    public sealed record VersionBody(uint? Version);

    public sealed record RevisionBody(uint? Version, string? Amount, DateOnly? ValidUntil, string? ScopeNote);

    public sealed record CloseBody(uint? Version, QuoteOutcome? Outcome, LossReason? LossReason, RevenuePlanInput? Plan);

    public sealed record AssignBody(uint? Version, Guid? UserId);

    public sealed record RevokeLinkBody(Guid? LinkId);

    public static void MapQuotes(this IEndpointRouteBuilder app)
    {
        var quotes = app.MapGroup("/api/quotes").RequireAuthorization();

        // R-5: the pipeline is never cached (docs/architecture.md); the browser must not keep it either.
        quotes.MapGet("", async (string? status, Guid? responsible, string? q, IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                var filter = status?.ToLowerInvariant() switch
                {
                    "open" => StatusFilter.Open,
                    "closed" => StatusFilter.Closed,
                    _ => StatusFilter.All,
                };
                return (await mediator.Send(new ListQuotesQuery(filter, responsible, q), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantImplicit);

        quotes.MapGet("/assignees", async (IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await mediator.Send(new ListAssigneesQuery(), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantImplicit);

        quotes.MapPost("", async (QuoteBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CreateQuoteCommand(body.CustomerId, body.Title, body.Amount, body.ValidUntil, body.ScopeNote), ct))
                .ToHttp(qd => Results.Created($"/api/quotes/{qd.Id}", qd)))
            .WithTenancy(Tenancy.TenantImplicit);

        quotes.MapGet("/{id}", async (Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await mediator.Send(new GetQuoteQuery(id), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantIdRoute);

        quotes.MapPut("/{id}", async (Guid id, QuoteBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new UpdateDraftCommand(id, body.Version, body.CustomerId, body.Title, body.Amount, body.ValidUntil, body.ScopeNote), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        quotes.MapPost("/{id}/send", async (Guid id, VersionBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new SendQuoteCommand(id, body.Version), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        quotes.MapPost("/{id}/revisions", async (Guid id, RevisionBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new AddRevisionCommand(id, body.Version, body.Amount, body.ValidUntil, body.ScopeNote), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        quotes.MapPut("/{id}/revisions/current", async (Guid id, RevisionBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new UpdateRevisionCommand(id, body.Version, body.Amount, body.ValidUntil, body.ScopeNote), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        quotes.MapPost("/{id}/close", async (Guid id, CloseBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CloseQuoteCommand(id, body.Version, body.Outcome, body.LossReason, body.Plan), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        // Spec 0009: the customer's approval link. The key is in this one answer only.
        quotes.MapPost("/{id}/approval-link", async (Guid id, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CreateApprovalLinkCommand(id), ct)).ToHttp(created => Results.Json(created, statusCode: StatusCodes.Status201Created)))
            .WithTenancy(Tenancy.TenantIdRoute);

        quotes.MapPost("/{id}/approval-link/revoke", async (Guid id, RevokeLinkBody? body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new RevokeApprovalLinkCommand(id, body?.LinkId), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        quotes.MapPost("/{id}/assign", async (Guid id, AssignBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new AssignQuoteCommand(id, body.Version, body.UserId), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);
    }
}
