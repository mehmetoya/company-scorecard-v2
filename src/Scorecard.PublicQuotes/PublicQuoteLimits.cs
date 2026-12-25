using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using Scorecard.Application.PublicQuotes;

namespace Scorecard.PublicQuotes;

/// <summary>
/// Counters per link in this process (plan 0009, R-9): a restart clears them and a second copy of the
/// app would count on its own. Idle counters are dropped by the limiter.
/// </summary>
internal sealed class PublicQuoteLimits(IOptions<PublicQuoteOptions> options) : IPublicQuoteLimits, IDisposable
{
    private readonly PartitionedRateLimiter<Guid> requests = PerLink(options.Value.KeyPermitLimit, options.Value.KeyWindow);
    private readonly PartitionedRateLimiter<Guid> approvals = PerLink(options.Value.ApprovalPermitLimit, options.Value.ApprovalWindow);

    public int? TakeRequest(Guid linkId) => Take(requests, linkId, options.Value.KeyWindow);

    public int? TakeApproval(Guid linkId) => Take(approvals, linkId, options.Value.ApprovalWindow);

    public void Dispose()
    {
        requests.Dispose();
        approvals.Dispose();
    }

    private static int? Take(PartitionedRateLimiter<Guid> limiter, Guid linkId, TimeSpan window)
    {
        using var lease = limiter.AttemptAcquire(linkId);
        if (lease.IsAcquired)
        {
            return null;
        }

        var wait = lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : window;
        return Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
    }

    private static PartitionedRateLimiter<Guid> PerLink(int permits, TimeSpan window) =>
        PartitionedRateLimiter.Create<Guid, Guid>(id => RateLimitPartition.GetFixedWindowLimiter(
            id, _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 }));
}
