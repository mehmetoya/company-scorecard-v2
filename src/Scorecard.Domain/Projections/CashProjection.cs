using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Jobs;

namespace Scorecard.Domain.Projections;

/// <summary>A waiting revenue line of an active job. An open-ended job that still runs on is not bounded.</summary>
public sealed record ExpectedIncome(Period Period, Money Amount, bool Bounded);

/// <summary>One projected month; <see cref="OneTimeExpense"/> is the part of <see cref="Expense"/> that does not repeat.</summary>
public sealed record ProjectedMonth(Period Period, Money Income, Money Expense, Money OneTimeExpense, Money Net, Money CumulativeNet);

/// <summary>Bounded jobs' waiting lines after the projected months, with the first and last month they fall in.</summary>
public sealed record BeyondProjection(Money Amount, Period? FirstMonth, Period? LastMonth);

/// <summary>
/// The 12 months after the current one (spec 0008 R-5, BR-15): expected income, expenses, net and
/// running net. Overdue lines and the current month's lines are in no month; overdue ones are summed apart.
/// </summary>
public sealed record CashProjection(IReadOnlyList<ProjectedMonth> Months, BeyondProjection Beyond, Money Overdue, int OverdueCount)
{
    public const int MonthCount = RevenueAllocation.HorizonMonths;

    public Money TotalIncome => Money.Sum(Months.Select(m => m.Income));

    public Money TotalExpense => Money.Sum(Months.Select(m => m.Expense));

    public Money TotalNet => TotalIncome - TotalExpense;

    public static CashProjection Build(Period currentMonth, IReadOnlyCollection<ExpectedIncome> waiting, IReadOnlyCollection<Expense> expenses)
    {
        ArgumentNullException.ThrowIfNull(waiting);
        ArgumentNullException.ThrowIfNull(expenses);
        var months = new List<ProjectedMonth>(MonthCount);
        var cumulative = Money.Zero;
        for (var ahead = 1; ahead <= MonthCount; ahead++)
        {
            var month = currentMonth.AddMonths(ahead);
            var counted = expenses.Where(e => e.OccursOn(month) is not null).ToList();
            var income = Money.Sum(waiting.Where(w => w.Period == month).Select(w => w.Amount));
            var expense = Money.Sum(counted.Select(e => e.Amount));
            var net = income - expense;
            cumulative += net;
            months.Add(new ProjectedMonth(month, income, expense, Money.Sum(counted.Where(e => !e.IsMonthly).Select(e => e.Amount)), net, cumulative));
        }

        var beyond = waiting.Where(w => w.Bounded && w.Period > currentMonth.AddMonths(MonthCount)).ToList();
        // BR-5 has one rule, the scorecard's too; every day of the current month gives the same answer.
        var overdue = waiting.Where(w => w.Period.DaysPast(currentMonth.LastDay) > 0).ToList();
        return new CashProjection(
            months,
            new BeyondProjection(
                Money.Sum(beyond.Select(w => w.Amount)),
                beyond.Count == 0 ? null : beyond.Min(w => w.Period),
                beyond.Count == 0 ? null : beyond.Max(w => w.Period)),
            Money.Sum(overdue.Select(w => w.Amount)),
            overdue.Count);
    }
}
