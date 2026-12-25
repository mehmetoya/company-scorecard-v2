using System.Globalization;
using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0002, R-6 and AC-6, AC-10: sign-in attempts per client address.</summary>
[Trait("Category", "Integration")]
public sealed class LoginRateLimitTests
{
    [Fact]
    public async Task EleventhAttempt_Returns429WithRetryAfter()
    {
        await using var api = await StartAsync(new LimitedApi(10, "00:01:00"));
        for (var i = 0; i < 10; i++)
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password)).StatusCode);
        }

        var limited = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("rate_limited", await limited.CodeAsync());
        var retryAfter = int.Parse(limited.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture);
        Assert.InRange(retryAfter, 1, 60);
    }

    [Fact]
    public async Task Window_Resets()
    {
        await using var api = await StartAsync(new LimitedApi(3, "00:00:02"));
        await ExhaustAsync(api, 3);
        var limited = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        var wait = int.Parse(limited.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture);

        // The rate limiter keeps its own clock (plan R-3): a real, short wait.
        await Task.Delay(TimeSpan.FromSeconds(wait) + TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        var again = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task Response_SameForUnknownEmail()
    {
        await using var api = await StartAsync(new LimitedApi(3, "00:01:00"));
        await ExhaustAsync(api, 3);

        var known = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        var unknown = await api.LoginAsync("yok@boreas.test", "yanlis-parola-1");

        Assert.Equal(HttpStatusCode.TooManyRequests, known.StatusCode);
        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.CodeAsync(), await unknown.CodeAsync());
        Assert.True(unknown.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task Limit_FromConfiguration()
    {
        await using var api = await StartAsync(new LimitedApi(2, "00:01:00"));
        await ExhaustAsync(api, 2);

        var limited = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task RefreshAndLogout_AreNotCounted()
    {
        // Spec 0002, R-6 (B-18): with the sign-in limit used up, renewing and signing out still work.
        await using var api = await StartAsync(new LimitedApi(1, "00:10:00"));
        var cookie = await api.SignInCookieAsync(Seed.BoreasOwner);
        var limited = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        for (var i = 0; i < 3; i++)
        {
            var (status, next) = await api.RefreshAsync(cookie);
            Assert.Equal(HttpStatusCode.OK, status);
            cookie = next!;
        }

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("Cookie", cookie);
        var loggedOut = await api.CreateHttpsClient(handleCookies: false).SendAsync(logout, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);
    }

    private static async Task<LimitedApi> StartAsync(LimitedApi api)
    {
        await api.InitializeAsync();
        return api;
    }

    private static async Task ExhaustAsync(ApiFactory api, int permits)
    {
        for (var i = 0; i < permits; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password)).StatusCode);
        }
    }

    private sealed class LimitedApi(int permits, string window) : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["Auth:LoginPermitLimit"] = permits.ToString(CultureInfo.InvariantCulture),
            ["Auth:LoginWindow"] = window,
        };
    }
}
