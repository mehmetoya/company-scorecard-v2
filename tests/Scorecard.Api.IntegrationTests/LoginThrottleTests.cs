using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Identity;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0011, R-3 and AC-3: open attempts and failures are counted apart, on the port itself.</summary>
[Trait("Category", "Integration")]
public sealed class LoginThrottleTests : IAsyncLifetime
{
    private const string Email = Seed.BoreasOwner;

    // A factory per test: these tests move the clock and leave attempts open.
    private readonly ShortWaitApi api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task OpenAttempts_AreNotFailures_AndHoldTheirSlot()
    {
        await FailAsync(4);
        Assert.Equal(LockState.Open, await BeginAsync());

        // The fifth slot is held by an attempt nobody closed: no sixth guess, and no lock either.
        var sixth = await BeginAsync();
        var closed = await CloseFailedAsync();
        var afterFifthFailure = await BeginAsync();

        Assert.Equal(LockState.Busy, sixth);
        Assert.True(closed);
        Assert.Equal(LockState.Locked, afterFifthFailure);
    }

    [Fact]
    public async Task AbandonedAttempts_ExpireBelowTheLimit()
    {
        // Two failures and three attempts that never closed (a crash): after one lock period the
        // slots are free again, and the two failures still count.
        await FailAsync(2);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(LockState.Open, await BeginAsync());
        }

        Assert.Equal(LockState.Busy, await BeginAsync());
        api.Clock.Advance(TimeSpan.FromMinutes(15));
        await FailAsync(2);

        Assert.Equal(LockState.Open, await BeginAsync());
        Assert.True(await CloseFailedAsync());
        Assert.Equal(LockState.Locked, await BeginAsync());
    }

    [Fact]
    public async Task Success_KeepsOtherOpenAttemptsCounted()
    {
        // Four guesses in flight when the owner signs in: they still hold their slots afterwards.
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(LockState.Open, await BeginAsync());
        }

        await CloseSucceededAsync();
        var next = await BeginAsync();
        var oneTooMany = await BeginAsync();
        var locked = new List<bool>();
        for (var i = 0; i < 5; i++)
        {
            locked.Add(await CloseFailedAsync());
        }

        Assert.Equal(LockState.Open, next);
        Assert.Equal(LockState.Busy, oneTooMany);
        Assert.Equal([false, false, false, false, true], locked);
    }

    [Fact]
    public async Task ExpiredLock_ParallelAttempts_OneSeesItEnd()
    {
        for (var round = 0; round < 5; round++)
        {
            await FailAsync(5);
            api.Clock.Advance(TimeSpan.FromMinutes(15));

            var states = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => BeginAsync()));

            Assert.Single(states, s => s == LockState.JustUnlocked);
            Assert.Equal(4, states.Count(s => s == LockState.Open));
            Assert.Equal(7, states.Count(s => s == LockState.Busy));

            // Close the five attempts; the last failure locks again for the next round.
            for (var i = 0; i < 5; i++)
            {
                await CloseFailedAsync();
            }

            api.Clock.Advance(TimeSpan.FromMinutes(15));
            Assert.Equal(LockState.JustUnlocked, await BeginAsync());
            await CloseSucceededAsync();
        }
    }

    private async Task FailAsync(int times)
    {
        for (var i = 0; i < times; i++)
        {
            Assert.NotEqual(LockState.Locked, await BeginAsync());
            await CloseFailedAsync();
        }
    }

    private Task<LockState> BeginAsync() => UseAsync(t => t.BeginAttemptAsync(Email, TestContext.Current.CancellationToken));

    private Task<bool> CloseFailedAsync() => UseAsync(t => t.RecordFailureAsync(Email, CancellationToken.None));

    private async Task<T> UseAsync<T>(Func<ILoginThrottle, Task<T>> call)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await call(scope.ServiceProvider.GetRequiredService<ILoginThrottle>());
    }

    private Task<bool> CloseSucceededAsync() =>
        UseAsync(async t =>
        {
            await t.RecordSuccessAsync(Email, CancellationToken.None);
            return true;
        });

    private sealed class ShortWaitApi : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } =
            new Dictionary<string, string> { ["Auth:AttemptWait"] = "00:00:00.300" };
    }
}
