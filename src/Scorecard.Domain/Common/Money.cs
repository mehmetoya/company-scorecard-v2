namespace Scorecard.Domain.Common;

/// <summary>
/// A management amount in the organization's single currency, VAT excluded (BR-9).
/// Always <see cref="decimal"/>, two fraction digits; never double or float.
/// </summary>
public readonly record struct Money : IComparable<Money>
{
    public Money(decimal amount) => Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static Money Zero => new(0m);

    public decimal Amount { get; }

    public static Money Sum(IEnumerable<Money> amounts)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        return new Money(amounts.Sum(m => m.Amount));
    }

    public int CompareTo(Money other) => Amount.CompareTo(other.Amount);

    public static Money operator +(Money left, Money right) => new(left.Amount + right.Amount);

    public static Money operator -(Money left, Money right) => new(left.Amount - right.Amount);

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    public static Money Add(Money left, Money right) => left + right;

    public static Money Subtract(Money left, Money right) => left - right;

    public override string ToString() => Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}
