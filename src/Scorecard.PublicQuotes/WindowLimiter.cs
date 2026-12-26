using System.Threading.RateLimiting;

namespace Scorecard.PublicQuotes;

/// <summary>
/// A fixed window that starts with its first request and says how much of it is left. The framework's
/// limiter always answers with the whole window, which for a daily limit can be a day too long, and it
/// does not run on the injected clock (docs/conventions.md, Time). The window is measured in elapsed time:
/// a correction of the server's wall clock neither stretches nor cuts it (B-42).
/// </summary>
internal sealed class WindowLimiter(int permits, TimeSpan window, TimeProvider clock) : RateLimiter
{
    private readonly Lock gate = new();

    /// <summary>When the window began; before the first request, when the counter was made.</summary>
    private long began = clock.GetTimestamp();
    private int used;

    /// <summary>
    /// Since the window ended; for a counter nobody has used yet, since it was made. The partitioned
    /// limiter drops a counter that has been idle for a while.
    /// </summary>
    public override TimeSpan? IdleDuration
    {
        get
        {
            lock (gate)
            {
                var idle = clock.GetElapsedTime(began) - (used > 0 ? window : TimeSpan.Zero);
                return idle >= TimeSpan.Zero ? idle : null;
            }
        }
    }

    public override RateLimiterStatistics? GetStatistics() => null;

    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        lock (gate)
        {
            var now = clock.GetTimestamp();
            var elapsed = clock.GetElapsedTime(began, now);
            if (used == 0 || elapsed >= window)
            {
                began = now;
                elapsed = TimeSpan.Zero;
                used = 0;
            }

            if (used + permitCount > permits)
            {
                return new Lease(window - elapsed);
            }

            used += permitCount;
            return Lease.Acquired;
        }
    }

    /// <summary>Nobody waits in a queue: a full window is refused at once.</summary>
    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) => new(AttemptAcquireCore(permitCount));

    private sealed class Lease(TimeSpan? retryAfter) : RateLimitLease
    {
        public static readonly Lease Acquired = new(null);

        public override bool IsAcquired => retryAfter is null;

        public override IEnumerable<string> MetadataNames => retryAfter is null ? [] : [MetadataName.RetryAfter.Name];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            metadata = metadataName == MetadataName.RetryAfter.Name ? retryAfter : null;
            return metadata is not null;
        }
    }
}
