using System.Globalization;

namespace Scorecard.Domain.Jobs;

/// <summary><c>İŞ-NNN</c> (BR-11, spec 0005 R-1): one sequence per organization from 1, never reset by the year.</summary>
public readonly record struct JobNumber
{
    public JobNumber(int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        Sequence = sequence;
    }

    public int Sequence { get; }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"İŞ-{Sequence:D3}");
}
