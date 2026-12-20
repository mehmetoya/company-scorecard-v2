using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;

namespace Scorecard.Api.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class ProblemDetailsTests(ProblemDetailsTests.FailingApi api) : IClassFixture<ProblemDetailsTests.FailingApi>
{
    [Fact]
    public async Task UnhandledError_Returns500WithTraceId()
    {
        var client = await api.SignedInClientAsync(Seed.BoreasOwner);

        var response = await client.GetAsync("/api/scorecard", TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var body = JsonDocument.Parse(text);
        Assert.Matches("^[0-9a-f]{32}$", body.RootElement.GetProperty("traceId").GetString());
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
        Assert.DoesNotContain("boom", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnyResponse_CarriesSecurityHeaders()
    {
        var response = await api.CreateHttpsClient().GetAsync("/api/scorecard", TestContext.Current.CancellationToken);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
    }

    public sealed class FailingApi : ApiFactory
    {
        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.RemoveAll<IScorecardReadModel>();
            services.AddScoped<IScorecardReadModel, Throwing>();
        }

        private sealed class Throwing : IScorecardReadModel
        {
            public Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken) => throw new InvalidOperationException("boom");
        }
    }
}
