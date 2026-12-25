using System.Globalization;
using System.Text.RegularExpressions;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Targets;

namespace Scorecard.Application.Targets;

public sealed record MonthTargetView(string Period, Money? Amount);

/// <summary><c>MonthsTotal</c> is the target (BR-7); <c>Manual</c> is only compared with it, <c>Difference</c> is null when equal.</summary>
public sealed record QuarterTargetView(int Quarter, Money? MonthsTotal, Money? Manual, Money? Difference);

/// <summary>One change: a month (<c>Period</c>) or a quarter typed by hand (<c>Quarter</c>). Null amounts mean "no target".</summary>
public sealed record TargetHistoryItem(DateTimeOffset At, string? By, string? Period, int? Quarter, Money? Before, Money? After);

/// <summary>One fiscal year as the targets page shows it. <c>Version</c> is null while the year has no record.</summary>
public sealed record TargetYearView(
    int Year, IReadOnlyList<int> Years, uint? Version, IReadOnlyList<MonthTargetView> Months, IReadOnlyList<QuarterTargetView> Quarters,
    Money? Total, IReadOnlyList<TargetHistoryItem> History);

/// <summary>Rules shared by reading and saving targets (spec 0007).</summary>
public static partial class TargetRules
{
    public static readonly AppError NoOrganization = new(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı.");

    public static readonly AppError Changed = new(ErrorKind.Conflict, "targets_changed", "Hedefler bu arada değişti; sayfayı yenileyip tekrar deneyin.");

    public static readonly AppError UnknownYear = new(ErrorKind.Validation, "validation", "Girilen bilgiler geçersiz.", new Dictionary<string, string[]>(StringComparer.Ordinal) { ["year"] = ["Bu mali yıl için hedef girilemez."] });

    /// <summary>The fiscal year that contains today in the organization's time zone.</summary>
    public static int CurrentYear(Organization organization, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return FiscalQuarter.Containing(Period.Current(clock, organization.TimeZone), organization.FiscalYearStartMonth).FiscalYear;
    }

    /// <summary>Last, this and next fiscal year, and every year that already has a record.</summary>
    public static IReadOnlyList<int> Selectable(int currentYear, IEnumerable<int> recorded) =>
        [.. recorded.Concat([currentYear - 1, currentYear, currentYear + 1]).Distinct().Order()];

    /// <summary>The broken rule of one typed amount, or null. Blank is allowed: it means "no target" (R-1).</summary>
    public static string? Problem(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!PlainAmount().IsMatch(text.Trim()))
        {
            return "Hedef sayı olmalı.";
        }

        return Parse(text) switch
        {
            null or >= 1_000_000_000_000m => "Hedef çok büyük.",
            < 0m => "Hedef 0 ya da daha büyük olmalı.",
            { } value when value != decimal.Truncate(value) => "Hedef kuruşsuz, tam lira olmalı.",
            _ => null,
        };
    }

    /// <summary>The amount of a text that has no <see cref="Problem"/>.</summary>
    public static Money? Amount(string? text) => string.IsNullOrWhiteSpace(text) ? null : new Money(Parse(text)!.Value);

    public static async Task<TargetYearView> ViewAsync(TargetYear year, bool recorded, IReadOnlyList<int> years, ITargetStore store, ITargetUsers users, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(year);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(users);
        return new TargetYearView(
            year.FiscalYear,
            years,
            recorded ? year.Version : null,
            [.. year.Months.Select(m => new MonthTargetView(m.Period.ToString(), m.Amount))],
            [.. year.Quarters.Select(q => new QuarterTargetView(q.Quarter, year.QuarterTotal(q.Quarter), q.Amount, year.QuarterDifference(q.Quarter)))],
            year.Total,
            recorded ? await HistoryAsync(year, store, users, cancellationToken).ConfigureAwait(false) : []);
    }

    /// <summary>
    /// R-4: newest first. Changes saved together share one instant; within it the later month comes
    /// first and a quarter typed by hand stands above its months.
    /// </summary>
    private static async Task<IReadOnlyList<TargetHistoryItem>> HistoryAsync(TargetYear year, ITargetStore store, ITargetUsers users, CancellationToken cancellationToken)
    {
        var cells = year.Months.Select((m, i) => (m.Id, Order: ((i / 3) * 4) + (i % 3), Period: (string?)m.Period.ToString(), Quarter: (int?)null))
            .Concat(year.Quarters.Select(q => (q.Id, Order: (q.Quarter * 4) - 1, Period: (string?)null, Quarter: (int?)q.Quarter)))
            .ToDictionary(c => c.Id);
        var events = await store.EventsAsync(cells.Keys, cancellationToken).ConfigureAwait(false);
        var names = await users.NamesAsync([.. events.Select(e => e.ActorUserId).Distinct()], cancellationToken).ConfigureAwait(false);
        return [.. events
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => cells[e.EntityId].Order)
            .Select(e => new TargetHistoryItem(
                e.OccurredAt, names.GetValueOrDefault(e.ActorUserId), cells[e.EntityId].Period, cells[e.EntityId].Quarter, Amount(e.Before), Amount(e.After)))];
    }

    private static decimal? Parse(string text) =>
        decimal.TryParse(text.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>"120000" or "120000.50"; never a grouped "120.000", which would read as 120.</summary>
    [GeneratedRegex(@"^-?[0-9]+(\.[0-9]{1,2})?$")]
    private static partial Regex PlainAmount();
}
