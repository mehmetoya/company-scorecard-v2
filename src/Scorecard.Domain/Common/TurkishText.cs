using System.Globalization;
using System.Text;

namespace Scorecard.Domain.Common;

/// <summary>
/// Turkish case folding for keys and search (spec 0003, R-5/R-6; Known trap: i/İ, ı/I). The
/// application folds, not the database collation: "IŞIK" and "ışık" share one key, "Vega" and
/// "VEGA" too, while the invariant culture would turn "I" into "i" and miss "ışık".
/// </summary>
public static class TurkishText
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Lower case by Turkish rules; leading and trailing white space removed.</summary>
    public static string Fold(string? text) => (text ?? string.Empty).Trim().ToLower(Turkish);

    /// <summary>A folded search term as a LIKE "contains" pattern; %, _ and \ match themselves.</summary>
    public static string ContainsPattern(string term)
    {
        var folded = Fold(term);
        var pattern = new StringBuilder(folded.Length + 2).Append('%');
        foreach (var c in folded)
        {
            if (c is '%' or '_' or '\\')
            {
                pattern.Append('\\');
            }

            pattern.Append(c);
        }

        return pattern.Append('%').ToString();
    }
}
