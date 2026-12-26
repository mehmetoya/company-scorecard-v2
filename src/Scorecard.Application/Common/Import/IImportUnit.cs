namespace Scorecard.Application.Common.Import;

/// <summary>
/// One import's save (plan 0012, R-4): a transaction that first locks the caller's organization, so a second
/// import of the same organization waits and then sees what the first one wrote.
/// </summary>
public interface IImportUnit
{
    /// <summary>Commits what <paramref name="work"/> saved when it answers true; otherwise nothing stays.</summary>
    Task<bool> RunAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken);

    /// <summary>Saves what was added; false when a record like one of them appeared meanwhile.</summary>
    Task<bool> SaveAsync(CancellationToken cancellationToken);

    /// <summary>Records who imported how much: "quotes: 12 added, 3 skipped" (R-11), never what (plan R-11).</summary>
    void AddEvent(string summary, DateTimeOffset now);
}
