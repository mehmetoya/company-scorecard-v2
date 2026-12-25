using Scorecard.Domain.Common;
using Scorecard.Domain.Targets;

namespace Scorecard.Application.Targets;

/// <summary>Targets of the caller's organization only (tenant filter).</summary>
public interface ITargetStore
{
    /// <summary>Tracked with its twelve months and four quarters; null when the year has no targets yet.</summary>
    Task<TargetYear?> FindAsync(int fiscalYear, CancellationToken cancellationToken);

    /// <summary>The fiscal years that have a record.</summary>
    Task<IReadOnlyList<int>> YearsAsync(CancellationToken cancellationToken);

    /// <summary>The change events of these months and quarters, in no particular order.</summary>
    Task<IReadOnlyList<EventLogEntry>> EventsAsync(IReadOnlyCollection<Guid> cellIds, CancellationToken cancellationToken);

    void Add(TargetYear year);

    void Add(EventLogEntry entry);

    /// <summary>
    /// Saves the year and the new events in one transaction, rewriting the year's row with its
    /// version check. False when someone else saved the year in the meantime (R-6): then nothing
    /// is written.
    /// </summary>
    Task<bool> SaveAsync(TargetYear year, CancellationToken cancellationToken);
}

/// <summary>Names of the caller's organization's users, by id only (docs/architecture.md, rule 4).</summary>
public interface ITargetUsers
{
    Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
