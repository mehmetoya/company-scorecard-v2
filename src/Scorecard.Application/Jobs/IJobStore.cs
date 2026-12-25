using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Jobs;

/// <summary>The list's filters: a status, and a Turkish-folded search in number, title and customer.</summary>
public sealed record JobFilter(JobStatus? Status, string? Search);

/// <summary>One job in the list; an open-ended job's contract amount is each month's amount (R-4).</summary>
public sealed record JobListItem(
    Guid Id, string Number, string Title, Guid CustomerId, string CustomerTitle, Money ContractAmount,
    AllocationKind Allocation, int? InstallmentCount, bool PlanEdited, string? EndMonth, JobStatus Status);

/// <summary>A won quote that has no job yet (R-3).</summary>
public sealed record OpenableQuote(Guid Id, string Number, string Title, string CustomerTitle, Money Amount);

/// <summary>What opening a job from a quote needs to know about it.</summary>
public sealed record QuoteSource(string Number, Guid CustomerId, string Title, QuoteStatus Status, Money? WonAmount, bool HasJob);

public enum JobSaveOutcome
{
    Saved = 1,

    /// <summary>Someone else changed the job in the meantime (R-9); nothing was written.</summary>
    Changed = 2,

    /// <summary>The quote already has a job (R-2); nothing was written.</summary>
    QuoteHasJob = 3,
}

/// <summary>Jobs of the caller's organization only (tenant filter).</summary>
public interface IJobStore
{
    Task<IReadOnlyList<JobListItem>> ListAsync(JobFilter filter, CancellationToken cancellationToken);

    Task<int> ActiveCountAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<OpenableQuote>> OpenableQuotesAsync(CancellationToken cancellationToken);

    Task<QuoteSource?> QuoteAsync(Guid quoteId, CancellationToken cancellationToken);

    Task<bool> CustomerExistsAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Tracked with its lines, for a change.</summary>
    Task<Job?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>As stored now, with its lines and the titles a reader sees, overdue counted for today; null when the organization has no such job.</summary>
    Task<JobDetail?> DetailAsync(Guid id, DateOnly today, CancellationToken cancellationToken);

    /// <summary>Spec 0006 R-7: the lines of one view: waiting ones by month, the oldest first; collected ones the latest first.</summary>
    Task<IReadOnlyList<CollectionItem>> CollectionsAsync(CollectionView view, DateOnly today, CancellationToken cancellationToken);

    void Add(Job job);

    void Add(EventLogEntry entry);

    /// <summary>
    /// Saves the job, its lines and the new events in one transaction. A changed job's row is always
    /// rewritten with <paramref name="expectedVersion"/> as its version check.
    /// </summary>
    Task<JobSaveOutcome> SaveAsync(Job job, uint? expectedVersion, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps every open-ended plan filled 12 months ahead (R-5). Called when plans are read; there is no
/// background job. Safe to call in parallel: a month is added once, and a removed line stays removed.
/// </summary>
public interface IOpenEndedPlans
{
    Task ExtendAsync(Period currentMonth, DateTimeOffset now, CancellationToken cancellationToken);
}
