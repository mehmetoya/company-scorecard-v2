namespace Scorecard.Application.Jobs;

/// <summary>
/// Hands out the organization's next job sequence (BR-11, spec 0005 R-1). Atomic, and separate from
/// the caller's unit of work: a number once given is never given again, even when the job is not saved.
/// </summary>
public interface IJobNumbers
{
    Task<int> NextAsync(CancellationToken cancellationToken);
}
