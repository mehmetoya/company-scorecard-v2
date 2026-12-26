namespace Scorecard.Application.Quotes;

/// <summary>
/// Hands out the next sequence of the caller's organization for a year (BR-11, spec 0003 R-1).
/// Atomic: parallel callers never get the same number, and a number once given is never given again.
/// </summary>
public interface IQuoteNumbers
{
    Task<int> NextAsync(int year, CancellationToken cancellationToken);

    /// <summary>
    /// The first of <paramref name="count"/> numbers in a row. Inside a transaction they belong to it: a
    /// rollback gives them back (plan 0012, R-4).
    /// </summary>
    Task<int> ReserveAsync(int year, int count, CancellationToken cancellationToken);
}
