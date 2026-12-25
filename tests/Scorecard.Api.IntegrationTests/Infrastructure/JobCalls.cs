using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

internal sealed record PlanDto(string Kind, string FirstMonth, int? Installments = null, string? LastMonth = null);

internal sealed record JobLineDto(Guid Id, string Period, string Amount, string Status);

internal sealed record JobDto(
    Guid Id, string Number, string Title, Guid CustomerId, string CustomerTitle, Guid? QuoteId, string? QuoteNumber,
    string ContractAmount, string Allocation, int? InstallmentCount, bool PlanEdited, string FirstMonth, string? PlannedThrough, string? EndMonth,
    string Status, string PlanTotal, uint Version, IReadOnlyList<JobLineDto> Lines);

internal sealed record JobRowDto(
    Guid Id, string Number, string Title, string CustomerTitle, string ContractAmount, string Allocation, int? InstallmentCount, bool PlanEdited, string? EndMonth, string Status);

internal sealed record JobSummaryDto(int ActiveCount);

internal sealed record JobListDto(JobSummaryDto Summary, IReadOnlyList<JobRowDto> Items);

internal sealed record OpenableQuoteDto(Guid Id, string Number, string Title, string CustomerTitle, string Amount);

internal sealed record QuoteJobDto(Guid Id, string Number);

internal sealed record WonQuoteDto(Guid Id, string Status, uint Version, QuoteJobDto? Job);

/// <summary>A job as spec 0006 shows it: when, by whom and how much was collected, and the days overdue.</summary>
internal sealed record CollectionLineDto(
    Guid Id, string Period, string Amount, string Status, int DaysOverdue, DateOnly? CollectedOn, string? CollectedByName, string? Note, bool IsRemainder);

internal sealed record CollectedJobDto(Guid Id, string Number, string Title, string Status, string ContractAmount, string PlanTotal, uint Version, DateOnly Today, IReadOnlyList<CollectionLineDto> Lines);

internal sealed record CollectionItemDto(
    Guid JobId, string JobNumber, string JobTitle, string CustomerTitle, uint JobVersion, Guid LineId, string Period, string Amount,
    string Status, int DaysOverdue, DateOnly? CollectedOn, string? CollectedByName, string? Note, bool IsRemainder);

internal sealed record CollectionListDto(DateOnly Today, string View, string Total, int Count, IReadOnlyList<CollectionItemDto> Items);

internal sealed record OverdueItemDto(string JobTitle, string Period, string Amount, int DaysOverdue);

internal sealed record MonthActualDto(string Period, string Actual);

internal sealed record ScorecardDto(
    string QuarterLabel, string QuarterActual, string MonthIncome, string MonthNet, string Overdue, int OverdueCount,
    IReadOnlyList<MonthActualDto> LastSixMonths, IReadOnlyList<OverdueItemDto> OverdueItems);

/// <summary>Job API calls and direct set-ups for the spec 0005 suites.</summary>
internal static class JobCalls
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The current month in the demo organizations' time zone, moved by <paramref name="add"/>.</summary>
    public static string Month(this ApiFactory api, int add = 0) => new Period(api.Today().Year, api.Today().Month).AddMonths(add).ToString();

    public static PlanDto OneTime(this ApiFactory api, int add = 0) => new("OneTime", api.Month(add));

    public static PlanDto Installments(this ApiFactory api, int count) => new("Installments", api.Month(), count);

    public static PlanDto OpenEnded(this ApiFactory api, int add = 0) => new("OpenEnded", api.Month(add));

    public static Task<HttpResponseMessage> PostJobAsync(this HttpClient client, Guid? customerId, string? title, string? amount, PlanDto? plan = null) =>
        client.PostAsJsonAsync("/api/jobs", new { customerId, title, amount, plan }, Ct);

    public static Task<HttpResponseMessage> PostJobFromQuoteAsync(this HttpClient client, Guid quoteId, PlanDto? plan = null) =>
        client.PostAsJsonAsync("/api/jobs", new { quoteId, plan }, Ct);

    /// <summary>A direct job for a new customer.</summary>
    public static async Task<JobDto> NewJobAsync(this HttpClient client, string amount, PlanDto? plan = null)
    {
        var customer = await client.NewCustomerAsync("Müşteri " + Guid.NewGuid().ToString("N")[..8]);
        return await (await client.PostJobAsync(customer.Id, "İş " + Guid.NewGuid().ToString("N")[..6], amount, plan)).ReadJobAsync();
    }

    public static async Task<JobDto> JobAsync(this HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JobDto>($"/api/jobs/{id}", QuoteCalls.Json, Ct))!;

    public static async Task<JobListDto> JobsAsync(this HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<JobListDto>("/api/jobs" + query, QuoteCalls.Json, Ct))!;

    public static async Task<IReadOnlyList<OpenableQuoteDto>> OpenableQuotesAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<List<OpenableQuoteDto>>("/api/jobs/openable-quotes", QuoteCalls.Json, Ct))!;

    public static Task<HttpResponseMessage> PutPlanAsync(this HttpClient client, Guid id, uint version, params (Guid? Id, string Period, string Amount)[] lines) =>
        client.PutAsJsonAsync($"/api/jobs/{id}/plan", new { version, lines = lines.Select(l => new { id = l.Id, period = l.Period, amount = l.Amount }) }, Ct);

    public static Task<HttpResponseMessage> EndJobAsync(this HttpClient client, Guid id, uint version, string lastMonth) =>
        client.PostAsJsonAsync($"/api/jobs/{id}/end", new { version, lastMonth }, Ct);

    public static Task<HttpResponseMessage> CompleteJobAsync(this HttpClient client, Guid id, uint version) =>
        client.PostAsJsonAsync($"/api/jobs/{id}/complete", new { version }, Ct);

    public static Task<HttpResponseMessage> CancelJobAsync(this HttpClient client, Guid id, uint version) =>
        client.PostAsJsonAsync($"/api/jobs/{id}/cancel", new { version }, Ct);

    public static Task<HttpResponseMessage> WinAsync(this HttpClient client, QuoteDto quote, PlanDto? plan = null) =>
        client.PostAsJsonAsync($"/api/quotes/{quote.Id}/close", new { version = quote.Version, outcome = "Won", plan }, Ct);

    public static async Task<WonQuoteDto> ReadWonAsync(this HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<WonQuoteDto>(QuoteCalls.Json, Ct))!;
    }

    public static async Task<JobDto> ReadJobAsync(this HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<JobDto>(QuoteCalls.Json, Ct))!;
    }

    public static Task<HttpResponseMessage> CollectAsync(this HttpClient client, Guid jobId, uint version, Guid lineId, DateOnly? on, string? amount, string? note = null) =>
        client.PostAsJsonAsync($"/api/jobs/{jobId}/lines/{lineId}/collect", new { version, collectedOn = on, amount, note }, Ct);

    public static Task<HttpResponseMessage> UndoCollectionAsync(this HttpClient client, Guid jobId, uint version, Guid lineId) =>
        client.PostAsJsonAsync($"/api/jobs/{jobId}/lines/{lineId}/undo-collection", new { version }, Ct);

    /// <summary>Collects a job's first line, by default whole and today.</summary>
    public static async Task<CollectedJobDto> CollectedAsync(this HttpClient client, ApiFactory api, JobDto job, string? amount = null, DateOnly? on = null) =>
        await (await client.CollectAsync(job.Id, job.Version, job.Lines[0].Id, on ?? api.Today(), amount ?? job.Lines[0].Amount)).ReadCollectedAsync();

    public static async Task<CollectedJobDto> CollectedJobAsync(this HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<CollectedJobDto>($"/api/jobs/{id}", QuoteCalls.Json, Ct))!;

    public static async Task<CollectionListDto> CollectionsAsync(this HttpClient client, string view) =>
        (await client.GetFromJsonAsync<CollectionListDto>($"/api/collections?view={view}", QuoteCalls.Json, Ct))!;

    public static async Task<ScorecardDto> ScorecardAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<ScorecardDto>("/api/scorecard", QuoteCalls.Json, Ct))!;

    /// <summary>The scorecard's actual for one of its last six months.</summary>
    public static async Task<string> ActualOfAsync(this HttpClient client, string period) =>
        (await client.ScorecardAsync()).LastSixMonths.Single(m => m.Period == period).Actual;

    public static async Task<CollectedJobDto> ReadCollectedAsync(this HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<CollectedJobDto>(QuoteCalls.Json, Ct))!;
    }

    public static (string Period, string Amount)[] Plan(this JobDto job) => [.. job.Lines.Select(l => (l.Period, l.Amount))];

    /// <summary>The database as one tenant sees it.</summary>
    public static ScorecardDbContext Db(this ApiFactory api, Guid tenantId) =>
        new(api.Services.CreateScope().ServiceProvider.GetRequiredService<DbContextOptions<ScorecardDbContext>>(), new TestTenant(tenantId));

    /// <summary>
    /// Marks a line collected in the database, with the date and person every collected line carries
    /// (spec 0006), so a spec 0005 test can show that a collected line is left alone.
    /// </summary>
    public static async Task MarkCollectedAsync(this ApiFactory api, Guid tenantId, Guid lineId)
    {
        await using var db = api.Db(tenantId);
        var updated = await db.RevenueLines.Where(l => l.Id == lineId).ExecuteUpdateAsync(
            u => u.SetProperty(l => l.Status, RevenueLineStatus.Collected).SetProperty(l => l.CollectedOn, api.Today()).SetProperty(l => l.CollectedBy, Guid.NewGuid()),
            Ct);
        Assert.Equal(1, updated);
    }

    /// <summary>A quote won before jobs existed: won in the database, without a job.</summary>
    public static async Task<Guid> WonQuoteWithoutJobAsync(this ApiFactory api, Guid tenantId, Guid customerId, decimal amount)
    {
        var now = api.Clock.GetUtcNow();
        var sequence = 900 + Random.Shared.Next(1, 90_000);
        var (quote, error) = Quote.Open(Guid.CreateVersion7(now), tenantId, new QuoteNumber(2025, sequence), customerId, "Eski kazanım", new Money(amount), api.Today(), null, Guid.NewGuid(), now, api.Today());
        Assert.Null(error);
        Assert.Null(quote!.Send(now, api.Today()));
        Assert.Null(quote.Win(now));
        await using var db = api.Db(tenantId);
        db.Quotes.Add(quote);
        await db.SaveChangesAsync(Ct);
        return quote.Id;
    }

    private sealed class TestTenant(Guid tenantId) : ITenantContext
    {
        public bool IsAuthenticated => true;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => tenantId;

        public Role Role => Role.Owner;
    }
}
