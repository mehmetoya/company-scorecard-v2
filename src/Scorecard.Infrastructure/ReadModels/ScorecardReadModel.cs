using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.ReadModels;

/// <summary>Read through the tenant filter only; the open quotes are never cached (docs/architecture.md).</summary>
internal sealed class ScorecardReadModel(ScorecardDbContext db) : IScorecardReadModel
{
    // No job, revenue line, expense or target tables yet; their specs replace the empty lists.
    public async Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken)
    {
        var openQuotes = await db.Quotes.AsNoTracking().WhereOpen().CurrentAmounts().ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ScorecardSources([], [], [], openQuotes, []);
    }
}
