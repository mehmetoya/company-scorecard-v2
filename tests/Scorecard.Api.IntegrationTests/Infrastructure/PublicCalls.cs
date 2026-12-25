using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

internal sealed record ApprovalLinkDto(string CreatedByName, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

internal sealed record LinkedQuoteDto(Guid Id, string Status, uint Version, QuoteJobDto? Job, ApprovalLinkDto? ApprovalLink);

internal sealed record CreatedLinkDto(string Key, DateTimeOffset ExpiresAt, LinkedQuoteDto Quote);

internal sealed record PublicApprovalDto(string Name, DateTimeOffset ApprovedAt);

internal sealed record PublicQuoteDto(
    string State, string Organization, string Number, string Title, int Revision, string Amount, string? ScopeNote, DateOnly ValidUntil,
    DateTimeOffset LinkExpiresAt, PublicApprovalDto? Approval);

/// <summary>
/// The API with a client address the test chooses. The limits per IP and per approval are out of the
/// way, because every test calls from the same address; PublicQuoteLimitTests sets its own.
/// </summary>
public class PublicApi : ApiFactory
{
    public const string ClientIp = "203.0.113.7";

    protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
    {
        ["PublicQuotes:IpPermitLimit"] = "100000",
        ["PublicQuotes:ApprovalPermitLimit"] = "100000",
    };

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IStartupFilter, ClientAddress>();

    private sealed class ClientAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers["X-Test-Ip"].FirstOrDefault() ?? ClientIp);
                return following(context);
            });
            next(app);
        };
    }
}

/// <summary>Customer link and public page calls for the spec 0009 suites.</summary>
internal static class PublicCalls
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> PostLinkAsync(this HttpClient client, Guid quoteId) =>
        client.PostAsync(new Uri($"/api/quotes/{quoteId}/approval-link", UriKind.Relative), null, Ct);

    public static Task<HttpResponseMessage> RevokeLinkAsync(this HttpClient client, Guid quoteId) =>
        client.PostAsync(new Uri($"/api/quotes/{quoteId}/approval-link/revoke", UriKind.Relative), null, Ct);

    public static async Task<CreatedLinkDto> NewLinkAsync(this HttpClient client, Guid quoteId)
    {
        var response = await client.PostLinkAsync(quoteId);
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<CreatedLinkDto>(QuoteCalls.Json, Ct))!;
    }

    public static async Task<LinkedQuoteDto> LinkedQuoteAsync(this HttpClient client, Guid quoteId) =>
        (await client.GetFromJsonAsync<LinkedQuoteDto>($"/api/quotes/{quoteId}", QuoteCalls.Json, Ct))!;

    public static Task<HttpResponseMessage> OpenAsync(this ApiFactory api, string? key, string? ip = null) => api.PublicAsync(HttpMethod.Get, "/public/quote", key, null, ip);

    public static Task<HttpResponseMessage> ApproveAsync(this ApiFactory api, string? key, int? revision = 0, string? name = "Deniz Örnek", string? ip = null) =>
        api.PublicAsync(HttpMethod.Post, "/public/quote/approval", key, new { revision, name }, ip);

    public static async Task<PublicQuoteDto> ReadPublicAsync(this HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<PublicQuoteDto>(QuoteCalls.Json, Ct))!;
    }

    private static async Task<HttpResponseMessage> PublicAsync(this ApiFactory api, HttpMethod method, string path, string? key, object? body, string? ip)
    {
        using var request = new HttpRequestMessage(method, path);
        if (key is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("QuoteKey", key);
        }

        if (ip is not null)
        {
            request.Headers.Add("X-Test-Ip", ip);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await api.CreateHttpsClient(handleCookies: false).SendAsync(request, Ct);
    }
}
