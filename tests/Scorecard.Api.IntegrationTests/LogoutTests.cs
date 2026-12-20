using System.Net;
using System.Net.Http.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class LogoutTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        var client = api.CreateHttpsClient(handleCookies: false);
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email = Seed.BoreasFinance, password = ApiFactory.Password }, TestContext.Current.CancellationToken);
        var cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("sk_refresh=", StringComparison.Ordinal)).Split(';')[0];

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("Cookie", cookie);
        var loggedOut = await client.SendAsync(logout, TestContext.Current.CancellationToken);

        // The old cookie value, replayed after logout, no longer refreshes.
        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        replay.Headers.Add("Cookie", cookie);
        var refreshed = await client.SendAsync(replay, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);
        Assert.Contains(loggedOut.Headers.GetValues("Set-Cookie"), c => c.StartsWith("sk_refresh=;", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Unauthorized, refreshed.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesWholeFamily()
    {
        // Spec 0002, AC-7: sign-out ends the chain, not just the newest token. Within the two-tab
        // grace window the older token would otherwise still open the session.
        var first = await api.SignInCookieAsync(Seed.BoreasSales);
        var (_, second) = await api.RefreshAsync(first);

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("Cookie", second!);
        var loggedOut = await api.CreateHttpsClient(handleCookies: false).SendAsync(logout, TestContext.Current.CancellationToken);
        var (older, _) = await api.RefreshAsync(first);

        Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, older);
    }
}
