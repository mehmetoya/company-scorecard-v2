using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.ReadModels;

/// <summary>Read through the tenant filter only; the open quotes are never cached (docs/architecture.md).</summary>
internal sealed class ScorecardReadModel(ScorecardDbContext db) : IScorecardReadModel
{
    // No job, revenue line or expense tables yet; their specs replace the empty lists.
    public async Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken)
    {
        var targets = await TargetsAsync(first, last, cancellationToken).ConfigureAwait(false);
        var openQuotes = await db.Quotes.AsNoTracking().WhereOpen().CurrentAmounts().ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ScorecardSources(targets, [], [], openQuotes, []);
    }

    /// <summary>Month targets only: the quarter typed by hand never reaches the scorecard (BR-7, spec 0007 R-3).</summary>
    private async Task<IReadOnlyList<AmountInPeriod>> TargetsAsync(Period first, Period last, CancellationToken cancellationToken) =>
        await db.MonthTargets
            .Where(m => m.Period >= first && m.Period <= last && m.Amount != null)
            .Select(m => new AmountInPeriod(m.Period, m.Amount!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
