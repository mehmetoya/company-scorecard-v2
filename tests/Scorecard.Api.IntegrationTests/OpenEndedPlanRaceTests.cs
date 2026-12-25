using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Domain.Jobs;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>
/// Spec 0005 AC-4, review round 1 I-1: a plan that loses every race stays short, so the log says so
/// and the read still answers.
/// </summary>
[Trait("Category", "Integration")]
public sealed class OpenEndedPlanRaceTests : IAsyncLifetime
{
    private readonly RacedApi api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task EveryAttemptLosesTheRace_ReadAnswers_AndTheLogSaysHowManyJobsAreLeft()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("40000", api.OpenEnded());
        await owner.NewJobAsync("15000", api.OpenEnded());
        api.MoveTo(new DateTime(2027, 1, 1, 0, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        api.Rival.Enabled = true;
        var read = await owner.JobAsync(job.Id);

        Assert.Equal(job.Plan(), read.Plan());
        Assert.Equal(5, api.Rival.Wins);
        var warning = Assert.Single(api.Log.Warnings);
        Assert.Equal(DevSeed.BoreasId, warning["TenantId"]);
        Assert.Equal(2, warning["JobsLeft"]);
        Assert.Equal(["JobsLeft", "TenantId", "{OriginalFormat}"], warning.Keys.Order(StringComparer.Ordinal));

        // Without the rival the next read catches up and has nothing to warn about.
        api.Rival.Enabled = false;
        Assert.Contains((await owner.JobAsync(job.Id)).Lines, l => l.Period == "2028-01");
        Assert.Single(api.Log.Warnings);
    }

    private sealed class RacedApi : ApiFactory
    {
        public RacedApi() => Rival = new RivalWriter(this);

        public RivalWriter Rival { get; }

        public PlanLog Log { get; } = new();

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.ConfigureDbContext<ScorecardDbContext>(o => o.AddInterceptors(Rival));
            services.AddSingleton<ILoggerProvider>(Log);
        }
    }

    /// <summary>Rewrites the open-ended jobs just before each save of them, so the save's version is stale.</summary>
    private sealed class RivalWriter(RacedApi api) : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }

        public int Wins { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && eventData.Context!.ChangeTracker.Entries<Job>().Any())
            {
                Wins++;
                await using var db = api.Db(DevSeed.BoreasId);
                await db.Jobs.ExecuteUpdateAsync(s => s.SetProperty(j => j.UpdatedAt, j => j.UpdatedAt), cancellationToken);
            }

            return result;
        }
    }

    /// <summary>The warnings of the plan extension, by their named values.</summary>
    private sealed class PlanLog : ILoggerProvider
    {
        public ConcurrentQueue<IReadOnlyDictionary<string, object?>> Warnings { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName.EndsWith("OpenEndedPlans", StringComparison.Ordinal) ? Warnings : null);

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<IReadOnlyDictionary<string, object?>>? warnings) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => warnings is not null && logLevel == LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel) && state is IEnumerable<KeyValuePair<string, object?>> values)
                {
                    warnings!.Enqueue(values.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal));
                }
            }
        }
    }
}
