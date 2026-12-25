using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Expenses;
using Scorecard.Domain.Expenses;

namespace Scorecard.Api.Endpoints;

/// <summary>Spec 0008: expenses and their categories. Months travel as "YYYY-MM", amounts as strings.</summary>
internal static class ExpenseEndpoints
{
    public sealed record ExpenseBody(uint? Version, DateOnly? Date, Guid? CategoryId, string? Amount, string? Description, ExpenseRecurrence? Recurrence, string? LastMonth)
    {
        public ExpenseInput Input => new(Date, CategoryId, Amount, Description, Recurrence, LastMonth);
    }

    public sealed record ExpenseVersionBody(uint? Version);

    public sealed record CategoryBody(string? Name);

    public static void MapExpenses(this IEndpointRouteBuilder app)
    {
        var expenses = app.MapGroup("/api/expenses").RequireAuthorization();

        expenses.MapGet("", async (string? month, Guid? categoryId, IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await mediator.Send(new ListExpensesQuery(month, categoryId), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantImplicit);

        expenses.MapPost("", async (ExpenseBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new CreateExpenseCommand(body.Input), ct)).ToHttp(e => Results.Created($"/api/expenses/{e.Id}", e)))
            .WithTenancy(Tenancy.TenantImplicit);

        expenses.MapGet("/{id}", async (Guid id, IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await mediator.Send(new GetExpenseQuery(id), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantIdRoute);

        expenses.MapPut("/{id}", async (Guid id, ExpenseBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new UpdateExpenseCommand(id, body.Version, body.Input), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        expenses.MapPost("/{id}/delete", async (Guid id, ExpenseVersionBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new DeleteExpenseCommand(id, body.Version), ct)).ToHttp())
            .WithTenancy(Tenancy.TenantIdRoute);

        var categories = app.MapGroup("/api/expense-categories").RequireAuthorization();

        categories.MapGet("", async (IMediator mediator, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await mediator.Send(new ListCategoriesQuery(), ct)).ToHttp();
            })
            .WithTenancy(Tenancy.TenantImplicit);

        categories.MapPost("", async (CategoryBody body, IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(new AddCategoryCommand(body.Name), ct)).ToHttp(c => Results.Created("/api/expense-categories", c)))
            .WithTenancy(Tenancy.TenantImplicit);
    }
}
