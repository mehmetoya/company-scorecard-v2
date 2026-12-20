using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class RefreshTests : IAsyncLifetime
{
    // A factory per test: these tests move the clock.
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Refresh_AfterAccessExpiry_IssuesNewAccessToken()
    {
        var client = await api.SignedInClientAsync(Seed.BoreasOwner);
        api.Clock.Advance(TimeSpan.FromMinutes(16));

        var expired = await client.GetAsync("/api/scorecard", TestContext.Current.CancellationToken);
        var refresh = await client.PostAsync("/api/auth/refresh", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var token = (await refresh.Content.ReadFromJsonAsync<ApiFactory.TokenBody>(TestContext.Current.CancellationToken))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/scorecard", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Refresh_AfterFourteenDays_ReturnsSessionExpired()
    {
        var client = await api.SignedInClientAsync(Seed.BoreasOwner);
        api.Clock.Advance(TimeSpan.FromDays(14) + TimeSpan.FromMinutes(1));

        var refresh = await client.PostAsync("/api/auth/refresh", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        using var body = JsonDocument.Parse(await refresh.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("session_expired", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Refresh_WithoutCookie_ReturnsSessionExpired()
    {
        var refresh = await api.CreateHttpsClient().PostAsync("/api/auth/refresh", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }
}
