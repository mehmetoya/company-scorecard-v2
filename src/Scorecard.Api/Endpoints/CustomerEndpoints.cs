using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Customers;

namespace Scorecard.Api.Endpoints;

internal static class CustomerEndpoints
{
    public sealed record CustomerBody(string? Title, string? ContactName, string? Email, string? Phone, IReadOnlyList<string?>? Tags);

    public static void MapCustomers(this IEndpointRouteBuilder app)
    {
        var customers = app.MapGroup("/api/customers").RequireAuthorization();

        customers.MapGet("", async (IMediator mediator, CancellationToken ct) => (await mediator.Send(new ListCustomersQuery(), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantImplicit);

        customers.MapPost("", async (CustomerBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CreateCustomerCommand(body.Title, body.ContactName, body.Email, body.Phone, body.Tags), ct))
                .ToHttp(c => Results.Created($"/api/customers/{c.Id}", c)))
            .WithTenancy(Tenancy.TenantImplicit);

        customers.MapPut("/{id}", async (Guid id, CustomerBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new UpdateCustomerCommand(id, body.Title, body.ContactName, body.Email, body.Phone, body.Tags), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);
    }
}
