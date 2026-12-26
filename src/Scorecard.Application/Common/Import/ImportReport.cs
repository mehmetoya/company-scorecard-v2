using Scorecard.Domain.Common;

namespace Scorecard.Application.Common.Import;

/// <summary>One problem, placed as Excel names it (R-3): row 12, column "D", its header, what the cell holds.</summary>
public sealed record RowError(int Row, string Column, string Header, string Value, string Message);

/// <summary>A row of the preview: its values in the template's column order, dates and amounts in the API's own form.</summary>
public sealed record ImportRowView(int Row, IReadOnlyList<string?> Cells, bool Skipped);

/// <summary>What an import would write, or has written (<see cref="Saved"/>). With an error nothing is written.</summary>
public sealed record ImportReport(
    bool Saved,
    int RowCount,
    int NewCount,
    int SkippedCount,
    IReadOnlyList<int> SkippedRows,
    Money? NewTotal,
    IReadOnlyList<string> IgnoredColumns,
    int ErrorCount,
    IReadOnlyList<RowError> Errors,
    IReadOnlyList<ImportRowView> Rows);
