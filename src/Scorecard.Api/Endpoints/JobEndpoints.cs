using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Common;
using Scorecard.Application.Jobs;
using Scorecard.Domain.Jobs;

namespace Scorecard.Api.Endpoints;

/// <summary>Spec 0005: jobs and their revenue plans. Months travel as "YYYY-MM", amounts as strings.</summary>
internal static class JobEndpoints
{
    public sealed record JobBody(Guid? QuoteId, Guid? CustomerId, string? Title, string? Amount, RevenuePlanInput? Plan);

    public sealed record PlanBody(uint? Version, IReadOnlyList<PlanLineInput>? Lines);

    public sealed record EndBody(uint? Version, string? LastMonth);

    public sealed record JobVersionBody(uint? Version);

    /// <summary>Spec 0006: <c>collectedOn</c> is "YYYY-MM-DD".</summary>
    public sealed record CollectBody(uint? Version, DateOnly? CollectedOn, string? Amount, string? Note);

    public static void MapJobs(this IEndpointRouteBuilder app)
    {
        var jobs = app.MapGroup("/api/jobs").RequireAuthorization();

        jobs.MapGet("", async (string? status, string? q, IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                JobStatus? filter = status?.ToLowerInvariant() switch
                {
                    "active" => JobStatus.Active,
                    "completed" => JobStatus.Completed,
                    "cancelled" => JobStatus.Cancelled,
                    _ => null,
                };
                return (await mediator.Send(new ListJobsQuery(filter, q), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantImplicit);

        jobs.MapGet("/openable-quotes", async (IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await mediator.Send(new ListOpenableQuotesQuery(), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantImplicit);

        jobs.MapPost("", async (JobBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CreateJobCommand(body.QuoteId, body.CustomerId, body.Title, body.Amount, body.Plan), ct))
                .ToHttp(job => Results.Created($"/api/jobs/{job.Id}", job)))
            .WithTenancy(Tenancy.TenantImplicit);

        jobs.MapGet("/{id}", async (Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await mediator.Send(new GetJobQuery(id), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantIdRoute);

        jobs.MapPut("/{id}/plan", async (Guid id, PlanBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new EditPlanCommand(id, body.Version, body.Lines), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        jobs.MapPost("/{id}/end", async (Guid id, EndBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new EndJobCommand(id, body.Version, body.LastMonth), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        jobs.MapPost("/{id}/complete", async (Guid id, JobVersionBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CompleteJobCommand(id, body.Version), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        jobs.MapPost("/{id}/cancel", async (Guid id, JobVersionBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CancelJobCommand(id, body.Version), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        jobs.MapPost("/{id}/lines/{lineId}/collect", async (Guid id, Guid lineId, CollectBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new RecordCollectionCommand(id, lineId, body.Version, body.CollectedOn, body.Amount, body.Note), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        jobs.MapPost("/{id}/lines/{lineId}/undo-collection", async (Guid id, Guid lineId, JobVersionBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new UndoCollectionCommand(id, lineId, body.Version), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);
    }
}
