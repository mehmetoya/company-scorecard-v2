using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.ReadModels;

internal sealed class ScorecardReadModel(ScorecardDbContext db) : IScorecardReadModel
{
    // Sources without a table yet stay empty; their specs replace these.
    public async Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken) =>
        new(await TargetsAsync(first, last, cancellationToken).ConfigureAwait(false), [], [], [], []);

    /// <summary>Month targets only: the quarter typed by hand never reaches the scorecard (BR-7, spec 0007 R-3).</summary>
    private async Task<IReadOnlyList<AmountInPeriod>> TargetsAsync(Period first, Period last, CancellationToken cancellationToken) =>
        await db.MonthTargets
            .Where(m => m.Period >= first && m.Period <= last && m.Amount != null)
            .Select(m => new AmountInPeriod(m.Period, m.Amount!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
