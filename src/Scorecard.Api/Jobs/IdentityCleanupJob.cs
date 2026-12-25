using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Api.Jobs;

/// <summary>
/// Runs <see cref="IdentityCleanup"/> at start and then once per <c>Auth:CleanupInterval</c>
/// (spec 0011, R-2); zero or less switches it off. A failed run is logged and the next one still comes.
/// </summary>
internal sealed partial class IdentityCleanupJob(IServiceScopeFactory scopes, LoginProtectionOptions options, TimeProvider clock, ILogger<IdentityCleanupJob> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.CleanupInterval <= TimeSpan.Zero)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.CleanupInterval, clock);
        do
        {
            await RunOnceAsync(stoppingToken).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var (tokens, counters) = await scope.ServiceProvider.GetRequiredService<IdentityCleanup>().RunAsync(stoppingToken).ConfigureAwait(false);
            LogDone(tokens, counters);
        }
#pragma warning disable CA1031 // One failed run (database down) must not end the job or the application.
        catch (Exception e) when (!stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogFailed(e);
        }
    }

    [LoggerMessage(EventId = 4100, EventName = "IdentityCleanup", Level = LogLevel.Information,
        Message = "Identity cleanup removed {Tokens} expired refresh tokens and {Counters} old sign-in counters")]
    private partial void LogDone(int tokens, int counters);

    [LoggerMessage(EventId = 4101, EventName = "IdentityCleanupFailed", Level = LogLevel.Error,
        Message = "Identity cleanup failed; the next run tries again")]
    private partial void LogFailed(Exception exception);
}
