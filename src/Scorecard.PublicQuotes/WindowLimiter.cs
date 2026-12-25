using System.Threading.RateLimiting;

namespace Scorecard.PublicQuotes;

/// <summary>
/// A fixed window that starts with its first request and says how much of it is left. The framework's
/// limiter always answers with the whole window, which for a daily limit can be a day too long, and it
/// does not run on the injected clock (docs/conventions.md, Time).
/// </summary>
internal sealed class WindowLimiter(int permits, TimeSpan window, TimeProvider clock) : RateLimiter
{
    private readonly Lock gate = new();
    private DateTimeOffset ends = DateTimeOffset.MinValue;
    private int used;

    /// <summary>Since the window ended: the partitioned limiter drops a counter that has been idle for a while.</summary>
    public override TimeSpan? IdleDuration
    {
        get
        {
            lock (gate)
            {
                var idle = clock.GetUtcNow() - ends;
                return idle >= TimeSpan.Zero ? idle : null;
            }
        }
    }

    public override RateLimiterStatistics? GetStatistics() => null;

    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (now >= ends)
            {
                ends = now + window;
                used = 0;
            }

            if (used + permitCount > permits)
            {
                return new Lease(ends - now);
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
