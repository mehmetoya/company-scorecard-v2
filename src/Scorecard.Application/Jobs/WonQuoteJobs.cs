using Scorecard.Application.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Jobs;

/// <summary>R-2: customer and title are the quote's, the contract amount is its last revision's (BR-4).</summary>
public sealed class WonQuoteJobs(IJobStore store, IJobNumbers numbers) : IWonQuoteJobs
{
    public async Task<AppError?> AddAsync(Quote quote, RevenuePlanInput? plan, Guid actorUserId, OrganizationNow now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var amount = quote.WonAmount ?? throw new InvalidOperationException("Only a won quote opens a job.");
        var job = new NewJob(quote.TenantId, quote.CustomerId, quote.Title, quote.Id, quote.Number, amount, plan, actorUserId);
        return (await JobAccess.AddJobAsync(store, numbers, job, now, cancellationToken).ConfigureAwait(false)).Error;
    }
}
