using System.Data.Common;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Persistence;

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

    [Fact]
    public async Task Wait_CountsTheTimeSpentInQueries()
    {
        // Review round 1, L-2: with every statement taking 100 ms, a 300 ms wait has room for about
        // one round of statements. Counting only the pauses would allow seven rounds. A slower
        // machine means fewer statements, never more.
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(LockState.Open, await BeginAsync());
        }

        api.Commands.Slow = true;
        var state = await BeginAsync();

        Assert.Equal(LockState.Busy, state);
        Assert.InRange(api.Commands.Count, 1, 12);
    }

    // Review round 1, L-3: PostgreSQL refuses U+0000 in text and Unicode normalization refuses broken
    // text. Such an e-mail is the client's error, and it must be refused before a slot is reserved.
    [Theory]
    [InlineData("a\\u0000b@boreas.test")]
    [InlineData("a\\u0007b@boreas.test")]
    [InlineData("a\\u0085b@boreas.test")]
    [InlineData("a\\ud800b@boreas.test")]
    [InlineData("a\\ufffeb@boreas.test")]
    public async Task UnusableEmail_Is400_AndReservesNoSlot(string escapedEmail)
    {
        using var body = new StringContent($$"""{"email":"{{escapedEmail}}","password":"yanlis-parola-1"}""", Encoding.UTF8, "application/json");

        var response = await api.CreateHttpsClient().PostAsync("/api/auth/login", body, TestContext.Current.CancellationToken);

        await using var scope = api.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().LoginThrottle.CountAsync(TestContext.Current.CancellationToken);
        Assert.Equal((HttpStatusCode.BadRequest, 0), (response.StatusCode, rows));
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

        public SlowCommands Commands { get; } = new();

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.ConfigureDbContext<ScorecardDbContext>(o => o.AddInterceptors(Commands));
    }

    /// <summary>A slow database, once switched on; counts the statements it slowed down.</summary>
    private sealed class SlowCommands : DbCommandInterceptor
    {
        private int count;

        public bool Slow { get; set; }

        public int Count => count;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await SlowDownAsync(cancellationToken);
            return result;
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await SlowDownAsync(cancellationToken);
            return result;
        }

        private async Task SlowDownAsync(CancellationToken cancellationToken)
        {
            if (Slow)
            {
                Interlocked.Increment(ref count);
                await Task.Delay(100, cancellationToken);
            }
        }
    }
}
