using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0011, R-6 and AC-6 (B-21): a request that cannot be read is the client's 400 in every environment.</summary>
[Trait("Category", "Integration")]
public sealed class BadRequestTests
{
    private const string Id = "01890000-0000-7000-8000-000000000000";

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task MalformedJsonOrId_Returns400WithCode(string environment)
    {
        await using var api = new EnvironmentApi(environment);
        await api.InitializeAsync();
        var client = await api.SignedInClientAsync(Seed.BoreasOwner);

        (HttpMethod Method, string Path, string? Body)[] requests =
        [
            (HttpMethod.Post, "/api/auth/login", "{\"email\": "),
            (HttpMethod.Post, "/api/quotes", "{\"title\": \"Yarım"),
            (HttpMethod.Post, "/api/quotes", "{\"customerId\": \"kimlik-degil\", \"title\": \"X\"}"),
            (HttpMethod.Put, $"/api/quotes/{Id}", "{\"customerId\": 5}"),
            (HttpMethod.Post, $"/api/quotes/{Id}/close", "{\"outcome\": \"Belki\"}"),
            (HttpMethod.Post, $"/api/quotes/{Id}/close", "{\"outcome\": \"Won\", \"plan\": {\"kind\": \"Haftalik\"}}"),
            (HttpMethod.Post, "/api/jobs", "{\"plan\": {\"kind\": \"Haftalik\"}}"),
            (HttpMethod.Post, "/api/expenses", "{\"date\": \"yarın\", \"categoryId\": \"kimlik-degil\"}"),
            (HttpMethod.Put, $"/api/expenses/{Id}", "{\"amount\": \"10\""),
            (HttpMethod.Get, "/api/expenses?categoryId=kimlik-degil", null),
            (HttpMethod.Post, "/api/customers", "null"),
            (HttpMethod.Post, "/public/quote/approval", "{\"revision\": "),
            (HttpMethod.Post, "/public/quote/approval", "{\"revision\": \"kimlik-degil\", \"name\": \"X\"}"),
            (HttpMethod.Post, "/public/quote/approval", "null"),
            (HttpMethod.Get, "/api/quotes/kimlik-degil", null),
            (HttpMethod.Get, "/api/quotes?responsible=kimlik-degil", null),
        ];
        foreach (var (method, path, body) in requests)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
            {
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            var what = $"{environment} {method} {path} {body} → {(int)response.StatusCode} {text}";
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, what);
            Assert.Equal(new MediaTypeHeaderValue("application/problem+json").MediaType, response.Content.Headers.ContentType?.MediaType);
            using var problem = JsonDocument.Parse(text);
            Assert.True(problem.RootElement.TryGetProperty("code", out var code) && code.GetString() == "bad_request", what);
            Assert.Matches("^[0-9a-f]{32}$", problem.RootElement.GetProperty("traceId").GetString());
            foreach (var inner in new[] { "Exception", "System.", "Scorecard.", "$.", "kimlik-degil", "QuoteBody", "ApprovalBody", "Guid", "   at " })
            {
                Assert.False(text.Contains(inner, StringComparison.Ordinal), $"'{inner}' in {what}");
            }
        }
    }

    [Fact]
    public async Task FieldErrors_KeepTheirShape()
    {
        await using var api = new EnvironmentApi("Production");
        await api.InitializeAsync();
        var client = await api.SignedInClientAsync(Seed.BoreasOwner);
        using var body = new StringContent("{}", Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/customers", body, TestContext.Current.CancellationToken);

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(problem.RootElement.GetProperty("errors").EnumerateObject().Any());
        Assert.False(problem.RootElement.TryGetProperty("code", out _));
    }

    private sealed class EnvironmentApi(string environment) : ApiFactory
    {
        // Development seeds its own demo data at start; the same password keeps the tests' sign-in working.
        protected override IReadOnlyDictionary<string, string> Settings { get; } =
            new Dictionary<string, string> { ["Seed:Password"] = Password };

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseEnvironment(environment);
        }
    }
}
