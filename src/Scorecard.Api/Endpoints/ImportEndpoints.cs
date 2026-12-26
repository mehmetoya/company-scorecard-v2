using Mediator;
using Scorecard.Api.Http;
using Scorecard.Application.Common;
using Scorecard.Application.Common.Import;
using Scorecard.Application.Customers;
using Scorecard.Application.Expenses;
using Scorecard.Application.Quotes;

namespace Scorecard.Api.Endpoints;

/// <summary>
/// Spec 0012: template, preview and import of each kind. The request body is the .xlsx itself; the
/// organization always comes from the caller, never from the file.
/// </summary>
internal static class ImportEndpoints
{
    private const string Workbook = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void MapImports(this IEndpointRouteBuilder app)
    {
        Map(app, "customers", new GetCustomerTemplateQuery(), (file, save) => new ImportCustomersCommand(file, save));
        Map(app, "quotes", new GetQuoteTemplateQuery(), (file, save) => new ImportQuotesCommand(file, save));
        Map(app, "expenses", new GetExpenseTemplateQuery(), (file, save) => new ImportExpensesCommand(file, save));
    }

    private static void Map(IEndpointRouteBuilder app, string kind, IQuery<Result<TemplateFile>> template, Func<byte[], bool, ICommand<Result<ImportReport>>> import)
    {
        var group = app.MapGroup($"/api/import/{kind}").RequireAuthorization();

        group.MapGet("/template", async (IMediator mediator, CancellationToken ct) =>
                (await mediator.Send(template, ct)).ToHttp(file => Results.File(file.Content, Workbook, file.FileName)))
            .WithTenancy(Tenancy.TenantImplicit);

        group.MapPost("/preview", (HttpContext http, IMediator mediator, CancellationToken ct) => SendAsync(http, mediator, save: false, ct))
            .RequireRateLimiting(UserRateLimit.ImportPolicy)
            .WithTenancy(Tenancy.TenantImplicit);

        group.MapPost("", (HttpContext http, IMediator mediator, CancellationToken ct) => SendAsync(http, mediator, save: true, ct))
            .RequireRateLimiting(UserRateLimit.ImportPolicy)
            .WithTenancy(Tenancy.TenantImplicit);

        async Task<IResult> SendAsync(HttpContext http, IMediator mediator, bool save, CancellationToken ct)
        {
            http.Response.Headers.CacheControl = "no-store";
            return (await mediator.Send(import(await ReadAsync(http.Request.Body, ct), save), ct)).ToHttp();
        }
    }

    /// <summary>At most one byte more than an import may have: enough to know that the file is too large.</summary>
    private static async Task<byte[]> ReadAsync(Stream body, CancellationToken cancellationToken)
    {
        using var file = new MemoryStream();
        var buffer = new byte[81_920];
        int read;
        while (file.Length <= ImportLimits.FileBytes && (read = await body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            file.Write(buffer, 0, (int)Math.Min(read, ImportLimits.FileBytes + 1 - file.Length));
        }

        return file.ToArray();
    }
}
