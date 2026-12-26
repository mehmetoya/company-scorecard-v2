using System.Globalization;
using Scorecard.Domain.Common;

namespace Scorecard.Application.Common.Import;

/// <summary>What one kind of record brings to an import; <typeparamref name="TRow"/> is a row as it was read.</summary>
public interface IImportKind<TRow>
    where TRow : class
{
    SheetTemplate Template { get; }

    /// <summary>The kind in the event log and in the keys: "quotes".</summary>
    string Name { get; }

    /// <summary>
    /// Two rows that say the same are two records (expenses), or one of them is a mistake (a customer's title).
    /// </summary>
    bool RepeatsAreRecords { get; }

    /// <summary>
    /// The row's values, after reporting what is wrong with them; the value of a wrong cell is left out, so
    /// nothing looks it up. Only rules that hold on any day (plan 0012, R-15).
    /// </summary>
    TRow Read(RowCells cells);

    /// <summary>
    /// What the row says, for finding it again (<see cref="ImportKeys.Join"/>); a customer's title key. Where
    /// repeats are not records a row with an error is asked too: null when it does not say.
    /// </summary>
    string? Identity(TRow row);

    /// <summary>Which of the keys a record of the organization already carries.</summary>
    Task<IReadOnlySet<string>> KnownAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>Reads what <see cref="Check"/> needs, once for all rows it is asked about.</summary>
    Task PrepareAsync(IReadOnlyCollection<TRow> rows, CancellationToken cancellationToken);

    /// <summary>
    /// The rules that depend on today and on the organization's other records. A row that was imported before
    /// is not asked; a row with an error is, for its other cells (AC-2: every problem at once).
    /// </summary>
    void Check(TRow row, RowCells cells);

    /// <summary>The row's problem when an earlier row of the file has the same identity and repeats are not records.</summary>
    void FailRepeated(RowCells cells, int firstRow);

    Money? AmountOf(TRow row);

    /// <summary>The row for the preview, in the template's column order.</summary>
    IReadOnlyList<string?> Show(TRow row);

    /// <summary>Adds the records and their events; the import saves them.</summary>
    Task AddAsync(IReadOnlyList<(TRow Row, string Key)> rows, CancellationToken cancellationToken);
}

/// <summary>
/// Preview and save are the same reading (R-2): a preview stops before writing, a save repeats everything
/// inside its transaction. One error anywhere and nothing is written (R-3).
/// </summary>
public sealed class ImportRun(IWorkbookFiles files, IImportUnit unit, TimeProvider clock)
{
    public async Task<Result<ImportReport>> RunAsync<TRow>(IImportKind<TRow> kind, byte[] file, bool save, CancellationToken cancellationToken)
        where TRow : class
    {
        ArgumentNullException.ThrowIfNull(kind);
        var read = files.Read(file, kind.Template);
        if (!read.IsSuccess)
        {
            return Result<ImportReport>.Fail(read.Error!);
        }

        if (!save)
        {
            return Result<ImportReport>.Ok((await PlanAsync(kind, read.Value!, cancellationToken).ConfigureAwait(false)).Report);
        }

        ImportReport? report = null;
        var lost = false;
        await unit.RunAsync(
            async ct =>
            {
                var plan = await PlanAsync(kind, read.Value!, ct).ConfigureAwait(false);
                report = plan.Report;
                if (report.ErrorCount > 0 || report.NewCount == 0)
                {
                    return false;
                }

                await kind.AddAsync(plan.New, ct).ConfigureAwait(false);
                unit.AddEvent(string.Create(CultureInfo.InvariantCulture, $"{kind.Name}: {report.NewCount} added, {report.SkippedCount} skipped"), clock.GetUtcNow());
                lost = !await unit.SaveAsync(ct).ConfigureAwait(false);
                return !lost;
            },
            cancellationToken).ConfigureAwait(false);
        return lost ? Result<ImportReport>.Fail(ImportErrors.Changed) : Result<ImportReport>.Ok(report! with { Saved = report!.ErrorCount == 0 && report.NewCount > 0 });
    }

    private static async Task<(ImportReport Report, List<(TRow Row, string Key)> New)> PlanAsync<TRow>(IImportKind<TRow> kind, Sheet sheet, CancellationToken cancellationToken)
        where TRow : class
    {
        var errors = new List<RowError>();
        var all = new List<Candidate<TRow>>();
        var first = new Dictionary<string, (int Row, int Count)>(StringComparer.Ordinal);
        foreach (var row in sheet.Rows)
        {
            var cells = new RowCells(row, kind.Template, sheet, errors);
            var value = kind.Read(cells);
            var whole = !cells.HasErrors;
            if ((whole || !kind.RepeatsAreRecords ? kind.Identity(value) : null) is not { } identity)
            {
                all.Add(new Candidate<TRow>(value, cells, whole, null, null));
                continue;
            }

            var seen = first.TryGetValue(identity, out var before) ? before : (Row: row.Number, Count: 0);
            first[identity] = (seen.Row, seen.Count + 1);
            var key = kind.RepeatsAreRecords ? ImportKeys.Hash(kind.Name, identity, seen.Count + 1) : identity;
            all.Add(new Candidate<TRow>(value, cells, whole, key, !kind.RepeatsAreRecords && seen.Count > 0 ? seen.Row : null));
        }

        var known = await kind.KnownAsync([.. all.Select(c => c.Key).OfType<string>().Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        bool IsKnown(Candidate<TRow> candidate) => candidate.Key is { } key && known.Contains(key);
        var asked = all.Where(c => !IsKnown(c)).ToList();
        await kind.PrepareAsync([.. asked.Select(c => c.Row)], cancellationToken).ConfigureAwait(false);
        foreach (var candidate in asked)
        {
            if (candidate.RepeatOf is { } firstRow)
            {
                kind.FailRepeated(candidate.Cells, firstRow);
            }
            else
            {
                kind.Check(candidate.Row, candidate.Cells);
            }
        }

        var fresh = asked.Where(c => c.Whole).ToList();
        var amounts = fresh.Select(c => kind.AmountOf(c.Row)).OfType<Money>().ToList();
        var skipped = all.Where(c => c.Whole && IsKnown(c)).Select(c => c.Cells.Row).ToList();
        var report = new ImportReport(
            false,
            sheet.Rows.Count,
            fresh.Count,
            skipped.Count,
            skipped,
            amounts.Count == 0 ? null : new Money(amounts.Sum(a => a.Amount)),
            sheet.IgnoredColumns,
            errors.Count,
            [.. errors.OrderBy(e => e.Row).ThenBy(e => e.Column.Length).ThenBy(e => e.Column, StringComparer.Ordinal).Take(ImportLimits.ShownErrors)],
            errors.Count > 0 ? [] : [.. all.Take(ImportLimits.ShownRows).Select(c => new ImportRowView(c.Cells.Row, kind.Show(c.Row), IsKnown(c)))]);
        return (report, [.. fresh.Select(c => (c.Row, c.Key!))]);
    }

    /// <param name="Whole">Its cells were read without an error; only such a row counts as new or skipped.</param>
    /// <param name="Key">Null when an error keeps the row from being told from others.</param>
    private sealed record Candidate<TRow>(TRow Row, RowCells Cells, bool Whole, string? Key, int? RepeatOf);
}
