namespace Scorecard.Domain.Common;

/// <summary>
/// A broken business rule (docs/conventions.md: expected failures are results, not exceptions).
/// <see cref="Field"/> names the input the rule is about, when there is one.
/// </summary>
public sealed record DomainError(string Code, string Message, string? Field = null);
