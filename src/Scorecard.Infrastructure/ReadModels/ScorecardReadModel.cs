using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;

namespace Scorecard.Infrastructure.ReadModels;

internal sealed class ScorecardReadModel : IScorecardReadModel
{
    // Spec 0001 has no quote, job, revenue line, expense or target tables; their specs replace these.
    public Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken) =>
        Task.FromResult(new ScorecardSources([], [], [], [], []));
}
