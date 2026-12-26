using System.Globalization;
using System.Net;
using Scorecard.Api.Http;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>B-33: the internal API's limit per user (docs/security.md).</summary>
[Trait("Category", "Integration")]
public sealed class UserRateLimitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OverTheLimit_Returns429WithRetryAfter_OnEveryEndpointTogether()
    {
        await using var api = await StartAsync(new LimitedApi("3"));
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/customers", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostInviteAsync("bir@boreas.test")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostInviteAsync(Seed.KuzeyOwner)).StatusCode);

        var limited = await owner.PostInviteAsync(Seed.KuzeySales);

        Assert.Equal((HttpStatusCode.TooManyRequests, "rate_limited"), (limited.StatusCode, await limited.CodeAsync()));
        Assert.InRange(int.Parse(limited.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture), 1, 600);
        // A second session of the same user does not start a new count.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await (await api.SignedInClientAsync(Seed.BoreasOwner)).GetAsync("/api/scorecard", Ct)).StatusCode);
    }

    [Fact]
    public async Task OthersAndTheSession_AreNotAffected()
    {
        await using var api = await StartAsync(new LimitedApi("1"));
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await owner.GetAsync("/api/customers", Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await owner.GetAsync("/api/customers", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await (await api.SignedInClientAsync(Seed.BoreasSales)).GetAsync("/api/customers", Ct)).StatusCode);
        // The page asks who is signed in first; a refusal there would show the sign-in form.
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/me", Ct)).StatusCode);
        // Renewing and signing out go on, or a busy page would end the session (B-18).
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync("/api/auth/refresh", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync("/api/auth/logout", null, Ct)).StatusCode);
    }

    [Fact]
    public void Default_Is300PerMinute()
    {
        // Not in appsettings.json: the class holds the only default.
        var limits = new UserRateLimitOptions();

        Assert.Equal((300, 20, TimeSpan.FromMinutes(1)), (limits.UserPermitLimit, limits.ImportPermitLimit, limits.UserWindow));
    }

    [Fact]
    public void ZeroLimit_StopsTheStart()
    {
        var api = new LimitedApi("0");

        var error = Assert.ThrowsAny<Exception>(() => api.Services);

        Assert.Contains("Api limits and window must be positive", error.ToString(), StringComparison.Ordinal);
    }

    private static async Task<LimitedApi> StartAsync(LimitedApi api)
    {
        await api.InitializeAsync();
        return api;
    }

    private sealed class LimitedApi(string permits) : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["Api:UserPermitLimit"] = permits,
            ["Api:UserWindow"] = "00:10:00",
        };
    }
}
