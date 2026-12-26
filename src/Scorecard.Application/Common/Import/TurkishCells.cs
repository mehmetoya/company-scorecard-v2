using System.Globalization;
using System.Text.RegularExpressions;
using Scorecard.Domain.Common;

namespace Scorecard.Application.Common.Import;

/// <summary>
/// Dates, amounts and months as Turkish users write them (spec 0012, R-6). A text with two readings
/// ("1.5", "1,234.56", "31.12.26") is not guessed: null.
/// </summary>
public static partial class TurkishCells
{
    private static readonly string[] DateFormats = ["d.M.yyyy", "d/M/yyyy", "yyyy-MM-dd"];

    public static DateOnly? Date(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return DateOnly.TryParseExact(text.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    /// <summary>"1.234,56", "1234,5", "₺1.234", "1.234,56 TL"; a dot only groups thousands (Known trap, B-23).</summary>
    public static decimal? Amount(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var match = AmountPattern().Match(text.Trim());
        if (!match.Success)
        {
            return null;
        }

        var plain = match.Groups["sign"].Value + match.Groups["whole"].Value.Replace(".", null, StringComparison.Ordinal) + match.Groups["cents"].Value.Replace(',', '.');
        return decimal.TryParse(plain, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ? amount : null;
    }

    /// <summary>"06.2027", "6/2027" or "2027-06".</summary>
    public static Period? Month(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        if (Period.TryParse(trimmed, out var iso))
        {
            return iso;
        }

        var match = MonthPattern().Match(trimmed);
        return match.Success && Period.TryParse($"{match.Groups["year"].Value}-{match.Groups["month"].Value.PadLeft(2, '0')}", out var month) ? month : null;
    }

    // [0-9], not \d: \d also matches the digits of other scripts.
    [GeneratedRegex(@"^(?<sign>-?)(?:₺\s*)?(?<whole>[1-9][0-9]{0,2}(?:\.[0-9]{3})+|[0-9]{1,18})(?<cents>,[0-9]{1,2})?(?:\s*(?:TL|TRY|₺))?$", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();

    [GeneratedRegex(@"^(?<month>[0-9]{1,2})[./](?<year>[0-9]{4})$", RegexOptions.CultureInvariant)]
    private static partial Regex MonthPattern();
}
