using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0002, R-5 and AC-5, AC-10: the account lock, counted per e-mail.</summary>
[Trait("Category", "Integration")]
public sealed class LockoutTests : IAsyncLifetime
{
    private const string Wrong = "yanlis-parola-1";

    // A factory per test: these tests move the clock and leave locks behind.
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task FiveFailures_LockEvenCorrectPassword()
    {
        for (var i = 0; i < 5; i++)
        {
            var failure = await api.LoginAsync(Seed.BoreasOwner, Wrong);
            Assert.Equal("invalid_credentials", await failure.CodeAsync());
        }

        var locked = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    [Fact]
    public async Task Lock_ExpiresAfterFifteenMinutes()
    {
        await FailAsync(Seed.BoreasOwner, 5);

        api.Clock.Advance(TimeSpan.FromMinutes(14));
        var stillLocked = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var open = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal("account_locked", await stillLocked.CodeAsync());
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
    }

    [Fact]
    public async Task Success_ResetsCounter()
    {
        await FailAsync(Seed.BoreasOwner, 4);
        var success = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        await FailAsync(Seed.BoreasOwner, 4);

        var stillOpen = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        Assert.Equal(HttpStatusCode.OK, stillOpen.StatusCode);
    }

    [Fact]
    public async Task UnknownEmail_LocksTheSameWay()
    {
        await FailAsync("yok@boreas.test", 5);
        await FailAsync(Seed.BoreasSales, 5);

        var unknown = await api.LoginAsync("yok@boreas.test", ApiFactory.Password);
        var known = await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password);

        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal("account_locked", await unknown.CodeAsync());
        Assert.Equal(await Detail(known), await Detail(unknown));
    }

    [Fact]
    public async Task ParallelFailures_StillLock()
    {
        // Review round 1, H-1: parallel guesses cannot get past the limit.
        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => api.LoginAsync(Seed.BoreasFinance, Wrong)));
        var codes = await Task.WhenAll(responses.Select(r => r.CodeAsync()));

        var locked = await api.LoginAsync(Seed.BoreasFinance, ApiFactory.Password);

        Assert.True(codes.Count(c => c == "invalid_credentials") <= 5, string.Join(",", codes));
        Assert.All(codes, c => Assert.True(c is "invalid_credentials" or "account_locked", c));
        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    [Fact]
    public async Task EquivalentSpelling_SharesTheCounter()
    {
        // Review round 1, H-2: "ſ" (U+017F) reaches the same account as "s"; it is the same counter.
        await FailAsync(Seed.BoreasOwner, 5);

        var locked = await api.LoginAsync("\u017Felim@boreas.te\u017Ft", ApiFactory.Password);

        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    [Fact]
    public async Task Threshold_FromConfiguration()
    {
        // AC-10: the lock threshold comes from configuration.
        await using var twoAttempts = new TwoAttemptsApi();
        await twoAttempts.InitializeAsync();
        await twoAttempts.LoginAsync(Seed.BoreasViewer, Wrong);
        await twoAttempts.LoginAsync(Seed.BoreasViewer, Wrong);

        var locked = await twoAttempts.LoginAsync(Seed.BoreasViewer, ApiFactory.Password);

        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    private async Task FailAsync(string email, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await api.LoginAsync(email, Wrong);
        }
    }

    private static async Task<string?> Detail(HttpResponseMessage response)
    {
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return body.RootElement.GetProperty("detail").GetString();
    }

    private sealed class TwoAttemptsApi : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } =
            new Dictionary<string, string> { ["Auth:MaxFailedAttempts"] = "2" };
    }
}
