using System.Threading.RateLimiting;
using Microsoft.Extensions.Time.Testing;
using Scorecard.PublicQuotes;

namespace Scorecard.Api.IntegrationTests;

/// <summary>B-42: the counter behind the public limits. The class is internal; the tests see it as the framework does, as a RateLimiter.</summary>
public sealed class WindowLimiterTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly CorrectedClock clock = new(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void NewCounter_IsNotIdle_SoTheCleanupLeavesIt()
    {
        // The framework drops a counter that says it has been idle for 10 seconds, also between its
        // creation and its first request.
        using var limiter = Limiter(1);

        Assert.Equal(TimeSpan.Zero, limiter.IdleDuration);
    }

    [Fact]
    public void Counter_IsIdleOnlyAfterItsWindow()
    {
        using var limiter = Limiter(1);
        Assert.True(Take(limiter));
        Assert.Null(limiter.IdleDuration);

        clock.Advance(Window + TimeSpan.FromSeconds(12));

        Assert.Equal(TimeSpan.FromSeconds(12), limiter.IdleDuration);
        Assert.True(Take(limiter));
        Assert.Null(limiter.IdleDuration);
    }

    [Theory]
    [InlineData(-24)]
    [InlineData(24)]
    public void WallClockCorrection_DoesNotMoveTheWindow(int hours)
    {
        using var limiter = Limiter(1);
        Assert.True(Take(limiter));

        clock.Correction = TimeSpan.FromHours(hours);

        clock.Advance(Window - TimeSpan.FromSeconds(1));
        using (var refused = limiter.AttemptAcquire())
        {
            Assert.False(refused.IsAcquired);
            Assert.True(refused.TryGetMetadata(MetadataName.RetryAfter, out var left));
            Assert.Equal(TimeSpan.FromSeconds(1), left);
        }

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(Take(limiter));
        Assert.False(Take(limiter));
    }

    /// <summary>As on a server: a correction changes the time of day, not the time that has passed (FakeTimeProvider moves both).</summary>
    private sealed class CorrectedClock(DateTimeOffset start) : FakeTimeProvider(start)
    {
        public TimeSpan Correction { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Correction;

        // The base class derives the timestamp from GetUtcNow, so the correction is taken out again.
        public override long GetTimestamp() => base.GetTimestamp() - Correction.Ticks;
    }

    private static bool Take(RateLimiter limiter)
    {
        using var lease = limiter.AttemptAcquire();
        return lease.IsAcquired;
    }

    private RateLimiter Limiter(int permits) =>
        (RateLimiter)Activator.CreateInstance(typeof(PublicQuoteOptions).Assembly.GetType("Scorecard.PublicQuotes.WindowLimiter", throwOnError: true)!, permits, Window, clock)!;
}
