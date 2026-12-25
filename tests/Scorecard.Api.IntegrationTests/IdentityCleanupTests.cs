using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0011, R-2 and AC-2 (B-14): what the daily cleanup removes and what it must leave.</summary>
[Trait("Category", "Integration")]
public sealed class IdentityCleanupTests : IAsyncLifetime
{
    private const string Wrong = "yanlis-parola-1";

    // A factory per test: these tests move the clock.
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Run_DeletesExpiredTokensAndOldCounters_KeepsLiveOnes()
    {
        // Two weeks ago: a chain of two tokens, one failure, and a lock nobody came back to.
        var old = await api.SignInCookieAsync(Seed.BoreasOwner);
        await api.RefreshAsync(old);
        await api.LoginAsync("eski@boreas.test", Wrong);
        await LockAsync("eski-kilit@boreas.test");

        // Today, at the very end of that chain: a new session, a fresh failure and a running lock.
        api.Clock.Advance(TimeSpan.FromDays(14));
        var live = await api.SignInCookieAsync(Seed.KuzeyOwner);
        await api.LoginAsync("yeni@boreas.test", Wrong);
        await LockAsync(Seed.BoreasSales);
        api.Clock.Advance(TimeSpan.FromMinutes(14));

        await RunAsync();

        var (tokens, counters) = await CountAsync();
        var (oldStatus, _) = await api.RefreshAsync(old);
        var (liveStatus, _) = await api.RefreshAsync(live);
        var locked = await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password);
        Assert.Equal(1, tokens);
        Assert.Equal(3, counters); // kuzey owner's empty row, "yeni", the running lock
        Assert.Equal(HttpStatusCode.Unauthorized, oldStatus);
        Assert.Equal(HttpStatusCode.OK, liveStatus);
        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    [Fact]
    public async Task Run_KeepsUsedTokensOfLiveChain_ReuseStillDetected()
    {
        var used = await api.SignInCookieAsync(Seed.BoreasOwner);
        var (_, latest) = await api.RefreshAsync(used);
        api.Clock.Advance(TimeSpan.FromDays(13));

        await RunAsync();
        var (reuse, _) = await api.RefreshAsync(used);
        var (afterReuse, _) = await api.RefreshAsync(latest!);

        // The used token is still known, so its return ends the whole chain.
        Assert.Equal(HttpStatusCode.Unauthorized, reuse);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse);
        Assert.Equal(2, (await CountAsync()).Tokens);
    }

    [Fact]
    public async Task Run_KeepsAJustEndedLock_SoItsEndIsStillRecorded()
    {
        await LockAsync(Seed.BoreasSales);
        api.Clock.Advance(TimeSpan.FromMinutes(29));
        await RunAsync();
        var kept = (await CountAsync()).Counters;

        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await RunAsync();

        Assert.Equal(1, kept);
        Assert.Equal(0, (await CountAsync()).Counters);
    }

    [Fact]
    public async Task Job_RunsAgainAfterADay()
    {
        // The job's first run finds no database (the test creates it later): it must survive that.
        await using var scheduled = new ScheduledApi();
        await scheduled.InitializeAsync();
        await scheduled.LoginAsync("eski@boreas.test", Wrong);
        Assert.Equal(1, await CountersAsync(scheduled));

        var remaining = 1;
        for (var i = 0; i < 100 && remaining > 0; i++)
        {
            scheduled.Clock.Advance(TimeSpan.FromDays(1));
            await Task.Delay(100, TestContext.Current.CancellationToken);
            remaining = await CountersAsync(scheduled);
        }

        Assert.Equal(0, remaining);
    }

    private async Task LockAsync(string email)
    {
        for (var i = 0; i < 5; i++)
        {
            await api.LoginAsync(email, Wrong);
        }
    }

    private async Task RunAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityCleanup>().RunAsync(TestContext.Current.CancellationToken);
    }

    private async Task<(int Tokens, int Counters)> CountAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        return (await db.RefreshTokens.CountAsync(TestContext.Current.CancellationToken), await db.LoginThrottle.CountAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<int> CountersAsync(ApiFactory target)
    {
        await using var scope = target.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().LoginThrottle.CountAsync(TestContext.Current.CancellationToken);
    }

    private sealed class ScheduledApi : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } =
            new Dictionary<string, string> { ["Auth:CleanupInterval"] = "1.00:00:00" };
    }
}
