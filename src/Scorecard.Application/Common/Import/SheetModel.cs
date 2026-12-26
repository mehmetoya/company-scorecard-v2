namespace Scorecard.Application.Common.Import;

/// <summary>What the template prepares a column's cells for, so that Excel does not turn a phone number into a number.</summary>
public enum ColumnFormat
{
    Text = 1,
    Date = 2,
    Amount = 3,
}

/// <summary>A column of an import file; it is found by its header, wherever it stands (plan 0012, R-18).</summary>
public sealed record SheetColumn(string Header, bool Required, ColumnFormat Format, string Help, string Example);

/// <summary>One import template: its sheet, its columns, and what its second sheet says.</summary>
public sealed record SheetTemplate(string SheetName, string FileName, IReadOnlyList<SheetColumn> Columns, IReadOnlyList<string> Notes);

public enum CellKind
{
    Blank = 0,
    Text = 1,
    Number = 2,
    Date = 3,

    /// <summary>The formula as text; it is never calculated (R-5).</summary>
    Formula = 4,

    /// <summary>A formula filled down from another cell: the file does not carry its text here.</summary>
    FormulaWithoutText = 5,

    /// <summary>"#YOK" and the like, or a value no column takes (TRUE, a time of day).</summary>
    Unusable = 6,
}

/// <summary>A cell as the file holds it; <see cref="Text"/> is what the user sees there.</summary>
/// <param name="Currency">Set when a number is shown in another currency than the lira: "$".</param>
public readonly record struct SheetCell(CellKind Kind, string Text, decimal Number = 0m, DateOnly Date = default, string? Currency = null)
{
    public static readonly SheetCell Blank = new(CellKind.Blank, string.Empty);
}

/// <summary>A data row with its Excel row number; the cells stand in the template's column order.</summary>
public sealed record SheetRow(int Number, IReadOnlyList<SheetCell> Cells);

/// <summary>A file that was read: its rows without the blank ones, each column's letter, and the headers nobody asked for.</summary>
public sealed record Sheet(IReadOnlyList<SheetRow> Rows, IReadOnlyList<string> ColumnLetters, IReadOnlyList<string> IgnoredColumns);

/// <summary>A template ready to download.</summary>
public sealed record TemplateFile(string FileName, byte[] Content);
