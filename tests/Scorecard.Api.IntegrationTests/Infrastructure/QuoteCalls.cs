using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

internal sealed record CustomerDto(Guid Id, string Title, string? ContactName, string? Email, string? Phone, int OpenQuoteCount, IReadOnlyList<string> Tags);

internal sealed record QuoteRowDto(
    Guid Id, string Number, int Revision, string Title, Guid CustomerId, string CustomerTitle, Guid ResponsibleUserId, string ResponsibleName,
    string Amount, string Status, string? LossReason, int? AgeDays, bool Expired, uint Version);

internal sealed record PipelineSummaryDto(int OpenCount, string OpenTotal);

internal sealed record ResponsibleDto(Guid Id, string Name);

internal sealed record LossReasonCountDto(string Reason, int Count);

internal sealed record WinRateDto(int Won, int Lost, int Abandoned, int Decided, int? Percent, IReadOnlyList<LossReasonCountDto> LossReasons);

internal sealed record AssigneeDto(Guid Id, string Name, string Role);

internal sealed record PipelineDto(PipelineSummaryDto Summary, WinRateDto WinRate, IReadOnlyList<QuoteRowDto> Items, IReadOnlyList<ResponsibleDto> Responsibles);

internal sealed record RevisionDto(int Number, string Amount, DateOnly ValidUntil, string? ScopeNote, DateTimeOffset CreatedAt, DateTimeOffset? SentAt);

internal sealed record QuoteDto(
    Guid Id, string Number, string Title, Guid CustomerId, string CustomerTitle, Guid ResponsibleUserId, string ResponsibleName,
    string Status, string? LossReason, string? WonAmount, int? AgeDays, bool Expired, uint Version, IReadOnlyList<RevisionDto> Revisions);

/// <summary>Customer and quote API calls for the spec 0003 suites.</summary>
internal static class QuoteCalls
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Today in the demo organizations' time zone, by the test clock.</summary>
    public static DateOnly Today(this ApiFactory api) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(api.Clock.GetUtcNow(), Istanbul).DateTime);

    /// <summary>Moves the test clock forward to an Istanbul wall-clock time (the fake clock never goes back).</summary>
    public static void MoveTo(this ApiFactory api, DateTime istanbulLocal)
    {
        var target = new DateTimeOffset(istanbulLocal, Istanbul.GetUtcOffset(istanbulLocal));
        if (target < api.Clock.GetUtcNow())
        {
            throw new InvalidOperationException("The test clock only moves forward.");
        }

        api.Clock.SetUtcNow(target.ToUniversalTime());
    }

    /// <summary>A customer with a unique title and an open draft quote for it.</summary>
    public static async Task<QuoteDto> DraftAsync(this HttpClient client, ApiFactory api, string amount = "100000", int validDays = 30, string? title = null)
    {
        var customer = await client.NewCustomerAsync("Müşteri " + Guid.NewGuid().ToString("N")[..8]);
        return await client.NewQuoteAsync(customer.Id, title ?? "Teklif " + Guid.NewGuid().ToString("N")[..6], amount, api.Today().AddDays(validDays));
    }

    /// <summary>A draft that has been sent (GÖNDERİLDİ, R0).</summary>
    public static async Task<QuoteDto> SentAsync(this HttpClient client, ApiFactory api, string amount = "100000", int validDays = 30)
    {
        var draft = await client.DraftAsync(api, amount, validDays);
        return await (await client.SendAsync(draft.Id, draft.Version)).ReadQuoteAsync();
    }

    /// <summary>A quote that was sent and then closed with the given outcome.</summary>
    public static async Task<QuoteDto> ClosedAsync(this HttpClient client, ApiFactory api, string outcome, string? lossReason = null)
    {
        var sent = await client.SentAsync(api);
        return await (await client.CloseAsync(sent.Id, sent.Version, outcome, lossReason)).ReadQuoteAsync();
    }

    public static async Task<IReadOnlyList<AssigneeDto>> AssigneesAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<List<AssigneeDto>>("/api/quotes/assignees", Json, Ct))!;

    /// <summary>The scorecard's open pipeline: total and count (spec 0004 R-3).</summary>
    public static async Task<(string Total, int Count)> OpenPipelineAsync(this HttpClient client)
    {
        using var scorecard = JsonDocument.Parse(await client.GetStringAsync("/api/scorecard", Ct));
        return (scorecard.RootElement.GetProperty("openPipeline").GetString()!, scorecard.RootElement.GetProperty("openQuoteCount").GetInt32());
    }

    public static Task<HttpResponseMessage> PostCustomerAsync(this HttpClient client, string? title, string? contactName = null, string? email = null, string? phone = null) =>
        client.PostAsJsonAsync("/api/customers", new { title, contactName, email, phone }, Ct);

    public static Task<HttpResponseMessage> PutCustomerAsync(this HttpClient client, Guid id, string? title, string? contactName = null, string? email = null, string? phone = null) =>
        client.PutAsJsonAsync($"/api/customers/{id}", new { title, contactName, email, phone }, Ct);

    public static async Task<CustomerDto> NewCustomerAsync(this HttpClient client, string title)
    {
        var response = await client.PostCustomerAsync(title);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CustomerDto>(Json, Ct))!;
    }

    public static async Task<IReadOnlyList<CustomerDto>> CustomersAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<List<CustomerDto>>("/api/customers", Json, Ct))!;

    public static Task<HttpResponseMessage> PostQuoteAsync(this HttpClient client, Guid? customerId, string? title, string? amount, DateOnly? validUntil, string? scopeNote = null) =>
        client.PostAsJsonAsync("/api/quotes", new { customerId, title, amount, validUntil, scopeNote }, Ct);

    public static async Task<QuoteDto> NewQuoteAsync(this HttpClient client, Guid customerId, string title, string amount, DateOnly validUntil, string? scopeNote = null)
    {
        var response = await client.PostQuoteAsync(customerId, title, amount, validUntil, scopeNote);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"POST /api/quotes → {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        }

        return (await response.Content.ReadFromJsonAsync<QuoteDto>(Json, Ct))!;
    }

    public static async Task<QuoteDto> QuoteAsync(this HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<QuoteDto>($"/api/quotes/{id}", Json, Ct))!;

    public static async Task<PipelineDto> PipelineAsync(this HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<PipelineDto>("/api/quotes" + query, Json, Ct))!;

    public static Task<HttpResponseMessage> PutDraftAsync(this HttpClient client, QuoteDto quote, string amount, DateOnly validUntil, string? title = null, string? scopeNote = null) =>
        client.PutAsJsonAsync($"/api/quotes/{quote.Id}", new { version = quote.Version, customerId = quote.CustomerId, title = title ?? quote.Title, amount, validUntil, scopeNote }, Ct);

    public static Task<HttpResponseMessage> SendAsync(this HttpClient client, Guid id, uint version) =>
        client.PostAsJsonAsync($"/api/quotes/{id}/send", new { version }, Ct);

    public static Task<HttpResponseMessage> AddRevisionAsync(this HttpClient client, Guid id, uint version, string amount, DateOnly validUntil, string? scopeNote = null) =>
        client.PostAsJsonAsync($"/api/quotes/{id}/revisions", new { version, amount, validUntil, scopeNote }, Ct);

    public static Task<HttpResponseMessage> PutRevisionAsync(this HttpClient client, Guid id, uint version, string amount, DateOnly validUntil, string? scopeNote = null) =>
        client.PutAsJsonAsync($"/api/quotes/{id}/revisions/current", new { version, amount, validUntil, scopeNote }, Ct);

    public static Task<HttpResponseMessage> CloseAsync(this HttpClient client, Guid id, uint version, string outcome, string? lossReason = null) =>
        client.PostAsJsonAsync($"/api/quotes/{id}/close", new { version, outcome, lossReason }, Ct);

    public static Task<HttpResponseMessage> AssignAsync(this HttpClient client, Guid id, uint version, Guid userId) =>
        client.PostAsJsonAsync($"/api/quotes/{id}/assign", new { version, userId }, Ct);

    public static async Task<QuoteDto> ReadQuoteAsync(this HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        }

        return (await response.Content.ReadFromJsonAsync<QuoteDto>(Json, Ct))!;
    }

    /// <summary>The field errors of a 400 ValidationProblem.</summary>
    public static async Task<IReadOnlyDictionary<string, string[]>> FieldErrorsAsync(this HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return body.RootElement.GetProperty("errors").Deserialize<Dictionary<string, string[]>>(Json)!;
    }

    public static async Task<Guid> UserIdAsync(this HttpClient client)
    {
        using var me = JsonDocument.Parse(await client.GetStringAsync("/api/me", Ct));
        return me.RootElement.GetProperty("userId").GetGuid();
    }
}
