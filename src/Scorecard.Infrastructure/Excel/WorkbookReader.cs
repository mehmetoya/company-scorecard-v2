using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Scorecard.Application.Common.Import;
using Scorecard.Domain.Common;

namespace Scorecard.Infrastructure.Excel;

/// <summary>
/// The template's columns from the first sheet of an .xlsx (spec 0012, R-5). Formulas are taken as text and
/// never calculated; every value keeps the type Excel gave it.
/// </summary>
internal static partial class WorkbookReader
{
    private const int MaxHeaderCells = 100;
    private const int ShownIgnoredColumns = 20;
    private const int LastRow = 1_048_576;
    private const int LastColumn = 16_384;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static Sheet Read(byte[] file, SheetTemplate template)
    {
        using var package = WorkbookPackage.Open(file);
        var workbook = package.FindWorkbook();
        var relations = package.Relations(workbook);
        var sheetPart = FindSheet(package, workbook, relations, template.SheetName);
        var texts = SharedTexts(package, PartOf(relations, "/sharedStrings"));
        var styles = CellStyles(package, PartOf(relations, "/styles"));
        using var xml = package.OpenPart(sheetPart) ?? throw WorkbookPackage.Broken();
        return ReadRows(new CellReader(xml, texts, styles), template);
    }

    private static string? PartOf(IReadOnlyList<WorkbookPackage.PartRelation> relations, string type) =>
        relations.FirstOrDefault(r => r.Type.EndsWith(type, StringComparison.Ordinal))?.Target;

    /// <summary>The sheet with the template's name, else the first one that is shown.</summary>
    private static string FindSheet(WorkbookPackage package, string workbook, IReadOnlyList<WorkbookPackage.PartRelation> relations, string name)
    {
        string? first = null;
        string? named = null;
        using var xml = package.OpenPart(workbook) ?? throw WorkbookPackage.NotAWorkbook();
        while (xml.Next())
        {
            if (xml.IsStart("workbookPr") && xml.Attribute("date1904") is ("1" or "true"))
            {
                // Its dates would be read four years off without a sign (plan 0012, R-7).
                throw new RefusedFileException("Dosya 1904 tarih sistemini kullanıyor. Verileri indirdiğiniz şablona kopyalayıp yeniden yükleyin.");
            }

            if (xml.IsStart("sheet") && xml.Attribute("state") is (null or "visible"))
            {
                var id = xml.Attribute("id");
                first ??= id;
                if (named is null && TurkishText.Fold(xml.Attribute("name")) == TurkishText.Fold(name))
                {
                    named = id;
                }
            }
        }

        var chosen = named ?? first;
        return relations.FirstOrDefault(r => r.Id == chosen && r.Type.EndsWith("/worksheet", StringComparison.Ordinal))?.Target ?? throw WorkbookPackage.Broken();
    }

    /// <summary>As the cells that name them: thousands of cells may share one long text, so each is looked at once (B-51).</summary>
    private static List<SheetCell> SharedTexts(WorkbookPackage package, string? part)
    {
        var texts = new List<SheetCell>();
        using var xml = part is null ? null : package.OpenPart(part);
        while (xml?.Next() == true)
        {
            if (xml.IsStart("si"))
            {
                texts.Add(AsText(RichText(xml, "si")));
            }
        }

        return texts;
    }

    /// <summary>The runs of a text joined, without the reading aid of East Asian text (rPh).</summary>
    private static string RichText(WorkbookPackage.PartReader xml, string element)
    {
        var text = new StringBuilder();
        var aid = false;
        var empty = xml.IsEmpty; // of this element: inside the loop the reader stands on others, such as <b/>
        while (!empty && xml.Next() && !xml.IsEnd(element))
        {
            if (xml.IsStart("rPh") || xml.IsEnd("rPh"))
            {
                aid = xml.IsStart("rPh") && !xml.IsEmpty;
            }
            else if (xml.IsStart("t"))
            {
                var run = xml.Text();
                text.Append(aid ? string.Empty : run);
                if (text.Length > WorkbookPackage.MaxTextLength)
                {
                    throw WorkbookPackage.TooLongText();
                }
            }
            else if (xml.IsStart(element))
            {
                throw WorkbookPackage.Broken();
            }
        }

        return Unescaped(text.ToString());
    }

    /// <summary>What each cell style makes of its number.</summary>
    private static List<NumberStyle> CellStyles(WorkbookPackage package, string? part)
    {
        var custom = new Dictionary<int, NumberStyle>();
        var styles = new List<NumberStyle>();
        var inCells = false;
        using var xml = part is null ? null : package.OpenPart(part);
        while (xml?.Next() == true)
        {
            if (xml.IsStart("numFmt") && Integer(xml.Attribute("numFmtId")) is { } id)
            {
                var code = xml.Attribute("formatCode") ?? string.Empty;
                custom[id] = new NumberStyle(DateFormats.IsDate(code), CurrencyFormats.Other(code));
            }
            else if (xml.IsStart("cellXfs"))
            {
                inCells = !xml.IsEmpty;
            }
            else if (xml.IsEnd("cellXfs"))
            {
                inCells = false;
            }
            else if (inCells && xml.IsStart("xf"))
            {
                var format = Integer(xml.Attribute("numFmtId")) ?? 0;
                styles.Add(custom.TryGetValue(format, out var style) ? style : new NumberStyle(DateFormats.IsBuiltInDate(format), null));
            }
        }

        return styles;
    }

    private static Sheet ReadRows(CellReader cells, SheetTemplate template)
    {
        Dictionary<int, int>? places = null;
        var letters = new string[template.Columns.Count];
        IReadOnlyList<string> ignored = [];
        var rows = new List<SheetRow>();
        while (cells.NextRow() is { } number)
        {
            if (places is null)
            {
                var headers = new List<(int Column, string Text)>();
                while (cells.NextCell() is { } column)
                {
                    var header = cells.Value();
                    if (!string.IsNullOrWhiteSpace(header.Text))
                    {
                        headers.Add((column, header.Text.Trim()));
                    }

                    if (headers.Count > MaxHeaderCells)
                    {
                        throw new RefusedFileException("İlk satırda çok fazla sütun var. Yalnız şablondaki sütunları bırakıp yeniden yükleyin.");
                    }
                }

                if (headers.Count > 0)
                {
                    (places, ignored) = Match(headers, template, letters);
                }

                continue;
            }

            var values = new SheetCell[template.Columns.Count];
            var filled = false;
            while (cells.NextCell() is { } column)
            {
                if (places.TryGetValue(column, out var place))
                {
                    values[place] = cells.Value();
                    filled |= values[place].Kind != CellKind.Blank;
                }
            }

            if (!filled)
            {
                continue;
            }

            if (rows.Count == ImportLimits.DataRows)
            {
                throw new RefusedFileException("Dosyada 5.000'den fazla satır var. Dosyayı bölüp parça parça yükleyin.");
            }

            rows.Add(new SheetRow(number, [.. values.Select(v => v.Kind == CellKind.Blank ? SheetCell.Blank : v)]));
        }

        if (places is null || rows.Count == 0)
        {
            throw new RefusedFileException("Dosyada aktarılacak satır yok. Başlıkların altına en az bir satır yazın.");
        }

        return new Sheet(rows, letters, ignored);
    }

    /// <summary>Every template column by its header, wherever it stands; a missing or doubled one refuses the file (R-18).</summary>
    private static (Dictionary<int, int> Places, IReadOnlyList<string> Ignored) Match(List<(int Column, string Text)> headers, SheetTemplate template, string[] letters)
    {
        var places = new Dictionary<int, int>();
        for (var i = 0; i < template.Columns.Count; i++)
        {
            var header = template.Columns[i].Header;
            var found = headers.Where(h => TurkishText.Fold(h.Text) == TurkishText.Fold(header)).ToList();
            if (found.Count != 1)
            {
                throw new RefusedFileException(found.Count == 0
                    ? $"\"{header}\" sütunu bulunamadı. Şablondaki başlıkları değiştirmeden kullanın."
                    : $"\"{header}\" sütunu birden fazla. Yalnız birini bırakın.");
            }

            places[found[0].Column] = i;
            letters[i] = Letters(found[0].Column);
        }

        return (places, [.. headers.Where(h => !places.ContainsKey(h.Column)).Take(ShownIgnoredColumns)
            .Select(h => h.Text.Length <= ImportLimits.ShownValueLength ? h.Text : string.Concat(h.Text.AsSpan(0, ImportLimits.ShownValueLength), "…"))]);
    }

    /// <summary>1 → "A", 27 → "AA".</summary>
    private static string Letters(int column)
    {
        var text = string.Empty;
        for (var rest = column; rest > 0; rest = (rest - 1) / 26)
        {
            text = (char)('A' + ((rest - 1) % 26)) + text;
        }

        return text;
    }

    /// <summary>"AB12" → 28; null when it is not a cell's name.</summary>
    private static int? ColumnOf(string reference)
    {
        var column = 0;
        foreach (var c in reference)
        {
            if (c is < 'A' or > 'Z')
            {
                break;
            }

            column = (column * 26) + (c - 'A' + 1);
            if (column > LastColumn)
            {
                return null;
            }
        }

        return column == 0 ? null : column;
    }

    private static int? Integer(string? text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Excel writes a character XML cannot carry as "_x000D_".</summary>
    private static string Unescaped(string text) => text.Contains("_x", StringComparison.Ordinal)
        ? EscapePattern().Replace(text, m => ((char)int.Parse(m.Groups[1].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)).ToString())
        : text;

    [GeneratedRegex("_x([0-9A-Fa-f]{4})_", RegexOptions.CultureInvariant)]
    private static partial Regex EscapePattern();

    private static SheetCell AsText(string text) => string.IsNullOrWhiteSpace(text) ? SheetCell.Blank : new SheetCell(CellKind.Text, text);

    /// <param name="Currency">The currency the number is shown in, when that is not the lira.</param>
    private readonly record struct NumberStyle(bool IsDate, string? Currency);

    /// <summary>Walks the sheet's rows and cells in the order the file has them.</summary>
    private sealed class CellReader(WorkbookPackage.PartReader xml, List<SheetCell> texts, List<NumberStyle> styles)
    {
        private int row;
        private int column;
        private bool rowEnded = true;

        /// <summary>The next row's number, or null at the end of the sheet.</summary>
        public int? NextRow()
        {
            while (xml.Next())
            {
                if (xml.IsStart("row"))
                {
                    var next = xml.Attribute("r") is { } r ? Integer(r) : row + 1;
                    if (next is not { } number || number <= row || number > LastRow)
                    {
                        throw WorkbookPackage.Broken();
                    }

                    (row, column, rowEnded) = (number, 0, xml.IsEmpty);
                    return row;
                }
            }

            return null;
        }

        /// <summary>The next cell's column, or null at the end of the row.</summary>
        public int? NextCell()
        {
            while (!rowEnded && xml.Next())
            {
                if (xml.IsEnd("row"))
                {
                    rowEnded = true;
                }
                else if (xml.IsStart("c"))
                {
                    var next = xml.Attribute("r") is { } r ? ColumnOf(r) : column + 1;
                    if (next is not { } place || place <= column || place > LastColumn)
                    {
                        throw WorkbookPackage.Broken();
                    }

                    return column = place;
                }
            }

            return null;
        }

        /// <summary>The cell the reader stands on, read to its end.</summary>
        public SheetCell Value()
        {
            var type = xml.Attribute("t");
            var style = Integer(xml.Attribute("s")) ?? 0;
            string? formula = null;
            string? value = null;
            var empty = xml.IsEmpty;
            while (!empty && xml.Next() && !xml.IsEnd("c"))
            {
                if (xml.IsStart("f"))
                {
                    formula = xml.Text();
                }
                else if (xml.IsStart("v"))
                {
                    value = xml.Text();
                }
                else if (xml.IsStart("is"))
                {
                    value = RichText(xml, "is");
                    type = "text";
                }
                else if (xml.IsStart("c") || xml.IsStart("row"))
                {
                    throw WorkbookPackage.Broken();
                }
                else
                {
                    continue;
                }
            }

            if (formula is not null)
            {
                return formula.Length == 0 ? new SheetCell(CellKind.FormulaWithoutText, "(formül)") : new SheetCell(CellKind.Formula, "=" + Unescaped(formula));
            }

            return string.IsNullOrEmpty(value) ? SheetCell.Blank : Typed(type, value, style);
        }

        private SheetCell Typed(string? type, string value, int style)
        {
            switch (type)
            {
                case "s":
                    return Integer(value) is { } index && index < texts.Count ? texts[index] : throw WorkbookPackage.Broken();
                case "text":
                    return AsText(value);
                case "str":
                    return AsText(Unescaped(value));
                case "b":
                    return new SheetCell(CellKind.Unusable, value == "1" ? "DOĞRU" : "YANLIŞ");
                case "e":
                    return new SheetCell(CellKind.Unusable, value);
                case "d":
                    return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso) ? AsDate(iso) : new SheetCell(CellKind.Unusable, value);
                case null or "n":
                    return AsNumber(value, style);
                default:
                    throw WorkbookPackage.Broken();
            }
        }

        private SheetCell AsNumber(string value, int style)
        {
            // Beyond this a decimal overflows; no amount, date or phone number comes near it.
            const double Largest = 1e18;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !(Math.Abs(number) < Largest))
            {
                return new SheetCell(CellKind.Unusable, value);
            }

            var shown = style < styles.Count ? styles[style] : default;
            if (shown.IsDate)
            {
                // Before 1 a number shows a time of day only; after 2958465 Excel itself has no date.
                return number is >= 1 and < 2_958_466 ? AsDate(DateTime.FromOADate(number)) : new SheetCell(CellKind.Unusable, value);
            }

            var exact = (decimal)number; // 15 significant digits: 0.30000000000000004 is 0.3 (plan 0012, R-8)
            return new SheetCell(CellKind.Number, exact.ToString("0.############", Turkish), exact, Currency: shown.Currency);
        }

        private static SheetCell AsDate(DateTime date) =>
            new(CellKind.Date, date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), Date: DateOnly.FromDateTime(date));
    }
}
