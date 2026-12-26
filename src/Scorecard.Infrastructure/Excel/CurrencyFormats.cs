using System.Globalization;
using System.Text;

namespace Scorecard.Infrastructure.Excel;

/// <summary>
/// Excel keeps an amount as a bare number; only the cell's number format says that it is not in lira (B-50).
/// </summary>
internal static class CurrencyFormats
{
    private const int ShownLength = 10;

    private static readonly HashSet<string> Lira = new(StringComparer.OrdinalIgnoreCase) { "₺", "TL", "TRY" };

    /// <summary>What people write as words. Other words ("KDV hariç") say nothing about the currency.</summary>
    private static readonly HashSet<string> OtherNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "USD", "EUR", "EURO", "AVRO", "DOLAR", "GBP", "STERLIN", "CHF", "JPY", "CNY", "RUB", "SAR", "AED", "AZN", "BGN", "RON", "SEK", "NOK", "DKK", "CAD", "AUD",
    };

    /// <summary>
    /// The first currency of the format that is not the lira, or null. A built-in currency format (5–8, 41–44)
    /// that the file does not spell out takes the currency of the computer that shows it, so it has none here.
    /// </summary>
    public static string? Other(string code)
    {
        var shown = new StringBuilder(); // the letters and signs the format prints around the number
        for (var i = 0; i < code.Length; i++)
        {
            switch (code[i])
            {
                case '"':
                    var quoted = End(code, i, '"');
                    shown.Append(code.AsSpan(i + 1, quoted - i - 1));
                    i = quoted;
                    break;
                case '[':
                    var closed = End(code, i, ']');
                    var inside = code.AsSpan(i + 1, closed - i - 1);
                    if (inside.StartsWith("$", StringComparison.Ordinal))
                    {
                        // "[$€-407]": the symbol, then the language; "[$-41F]" is a language only.
                        var dash = inside.LastIndexOf('-');
                        var symbol = (dash < 0 ? inside[1..] : inside[1..dash]).Trim().ToString();
                        if (symbol.Length > 0 && !Lira.Contains(symbol))
                        {
                            return Shown(symbol);
                        }
                    }

                    i = closed;
                    break;
                case '\\' when i + 1 < code.Length:
                    shown.Append(code[++i]);
                    break;
                case '_' or '*':
                    i++; // the width of a character, or one that fills the cell
                    break;
                default:
                    shown.Append(char.GetUnicodeCategory(code[i]) == UnicodeCategory.CurrencySymbol ? code[i] : ' ');
                    break;
            }
        }

        return Named(shown.ToString());
    }

    private static string? Named(string text)
    {
        foreach (var c in text)
        {
            if (char.GetUnicodeCategory(c) == UnicodeCategory.CurrencySymbol && c != '₺')
            {
                return c.ToString();
            }
        }

        var word = new string([.. text.Select(c => char.IsLetter(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(OtherNames.Contains);
        return word is null ? null : Shown(word);
    }

    private static int End(string code, int from, char end)
    {
        var at = code.IndexOf(end, from + 1);
        return at < 0 ? code.Length : at;
    }

    private static string Shown(string symbol) => symbol.Length <= ShownLength ? symbol : symbol[..ShownLength];
}
