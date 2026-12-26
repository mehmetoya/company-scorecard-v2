using System.Globalization;
using FluentValidation.Results;
using Scorecard.Domain.Common;

namespace Scorecard.Application.Common.Import;

/// <summary>
/// Reads one row's cells as the values a record needs and collects what is wrong with them, one problem per
/// cell. A value that could mean two things is an error, never a guess (R-6).
/// </summary>
public sealed class RowCells(SheetRow row, SheetTemplate template, Sheet sheet, ICollection<RowError> errors)
{
    private const int FirstYear = 2000;
    private const int LastYear = 2099;

    private readonly HashSet<int> wrong = [];

    public int Row => row.Number;

    public bool HasErrors => wrong.Count > 0;

    /// <summary>Whether a problem was found in the cell; a rule that needs its value has nothing to say then.</summary>
    public bool IsWrong(string header) => wrong.Contains(IndexOf(header));

    /// <summary>The cell's text, trimmed; null when blank. A formula is taken as the text it is (R-5).</summary>
    public string? Text(string header)
    {
        var cell = Cell(header);
        if (IsTooLong(header, cell))
        {
            return null;
        }

        switch (cell.Kind)
        {
            case CellKind.FormulaWithoutText:
                Fail(header, "Formül kabul edilmez; hücreye değeri yazın.");
                return null;
            case CellKind.Unusable:
                Fail(header, "Hücredeki değer okunamadı; metin olarak yazın.");
                return null;
            default:
                var text = cell.Text.Trim();
                if (!InputText.IsStorable(text))
                {
                    // Some of these texts go straight into a query (a customer's title, a category).
                    Fail(header, "Hücrede geçersiz bir karakter var; metni silip yeniden yazın.");
                    return null;
                }

                return text.Length == 0 ? null : text;
        }
    }

    public DateOnly? Date(string header)
    {
        const string Format = "Tarihi gün.ay.yıl biçiminde yazın: 31.12.2026.";
        var cell = Cell(header);
        if (IsBlankOrFormula(header, cell))
        {
            return null;
        }

        var date = cell.Kind switch
        {
            CellKind.Date => cell.Date,
            CellKind.Text => TurkishCells.Date(cell.Text),
            _ => null,
        };
        if (date is null)
        {
            Fail(header, Format);
            return null;
        }

        if (date.Value.Year is < FirstYear or > LastYear)
        {
            Fail(header, "Tarih 2000 ile 2099 arasında olmalı.");
            return null;
        }

        return date;
    }

    /// <summary>The amount in the form the validators read: "1234.56".</summary>
    public string? Amount(string header)
    {
        var cell = Cell(header);
        if (IsBlankOrFormula(header, cell))
        {
            return null;
        }

        if (cell.Kind == CellKind.Date)
        {
            Fail(header, "Excel bu hücreyi tarihe çevirmiş; tutarı 1.234,56 biçiminde yeniden yazın.");
            return null;
        }

        if (cell.Currency is { } currency)
        {
            Fail(header, $"Hücre {currency} biçiminde; yalnız TL tutar aktarılır. TL karşılığını yazıp hücrenin para birimini kaldırın.");
            return null;
        }

        var amount = cell.Kind switch
        {
            CellKind.Number => cell.Number,
            CellKind.Text => TurkishCells.Amount(cell.Text),
            _ => null,
        };
        if (amount is null)
        {
            Fail(header, "Tutarı 1.234,56 biçiminde yazın.");
            return null;
        }

        return amount.Value.ToString(CultureInfo.InvariantCulture);
    }

    public Period? Month(string header)
    {
        var cell = Cell(header);
        if (IsBlankOrFormula(header, cell))
        {
            return null;
        }

        var month = cell.Kind switch
        {
            CellKind.Date when cell.Date.Year >= FirstYear => new Period(cell.Date.Year, cell.Date.Month),
            CellKind.Text => TurkishCells.Month(cell.Text),
            _ => (Period?)null,
        };
        if (month is null)
        {
            Fail(header, "Ayı ay.yıl biçiminde yazın: 06.2027.");
        }

        return month;
    }

    /// <summary>A cell has one problem: the first one found.</summary>
    public void Fail(string header, string message)
    {
        var column = IndexOf(header);
        if (wrong.Add(column))
        {
            var value = row.Cells[column].Text;
            errors.Add(new RowError(row.Number, sheet.ColumnLetters[column], template.Columns[column].Header, Shown(value), message));
        }
    }

    /// <summary>The form's own rules (plan 0012, R-5): each broken one goes to the column its field came from.</summary>
    public void Fail(ValidationResult result, Func<string, string> headerOf)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(headerOf);
        foreach (var failure in result.Errors)
        {
            Fail(headerOf(failure.PropertyName), failure.ErrorMessage);
        }
    }

    public void Fail(DomainError? error, Func<string, string> headerOf)
    {
        ArgumentNullException.ThrowIfNull(headerOf);
        if (error is not null)
        {
            Fail(headerOf(error.Field ?? string.Empty), error.Message);
        }
    }

    private bool IsTooLong(string header, SheetCell cell)
    {
        if (cell.Text.Length <= ImportLimits.CellTextLength)
        {
            return false;
        }

        Fail(header, "Hücredeki metin çok uzun.");
        return true;
    }

    private bool IsBlankOrFormula(string header, SheetCell cell)
    {
        if (IsTooLong(header, cell))
        {
            return true;
        }

        if (cell.Kind is CellKind.Formula or CellKind.FormulaWithoutText)
        {
            Fail(header, "Formül kabul edilmez; hücreye değeri yazın.");
            return true;
        }

        return cell.Kind != CellKind.Unusable && string.IsNullOrWhiteSpace(cell.Text);
    }

    private SheetCell Cell(string header) => row.Cells[IndexOf(header)];

    private int IndexOf(string header)
    {
        for (var i = 0; i < template.Columns.Count; i++)
        {
            if (template.Columns[i].Header == header)
            {
                return i;
            }
        }

        throw new ArgumentException($"The template has no column \"{header}\".", nameof(header));
    }

    private static string Shown(string value) =>
        value.Length <= ImportLimits.ShownValueLength ? value : string.Concat(value.AsSpan(0, ImportLimits.ShownValueLength), "…");
}
