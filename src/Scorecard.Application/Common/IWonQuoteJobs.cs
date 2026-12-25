using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Common;

/// <summary>
/// Opens the job of a quote that is being won (BR-4, spec 0005 R-2). It only adds the job, its plan
/// and its event to the unit of work: the caller's save writes them together with the quote, so
/// neither exists without the other. The actor is a parameter because a public approval has no
/// signed-in user. A non-null result is the reason no job can be opened; then nothing may be saved.
/// </summary>
public interface IWonQuoteJobs
{
    Task<AppError?> AddAsync(Quote quote, RevenuePlanInput? plan, Guid actorUserId, OrganizationNow now, CancellationToken cancellationToken);
}
