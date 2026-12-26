using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Scorecard.Application.Common.Import;

/// <summary>
/// The mark an imported record keeps, so that its row is not imported again (plan 0012, R-3): a hash of what
/// the row says and of its turn among the rows of the file that say the same.
/// </summary>
public static class ImportKeys
{
    public const int Length = 64;

    /// <summary>The row's values as one text; each value carries its length, so no two rows can run together.</summary>
    public static string Join(params ReadOnlySpan<string?> values)
    {
        var text = new StringBuilder();
        foreach (var value in values)
        {
            text.Append(CultureInfo.InvariantCulture, $"{value?.Length ?? -1}:{value}|");
        }

        return text.ToString();
    }

    public static string Hash(string kind, string row, int turn) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Join("v1", kind, row, turn.ToString(CultureInfo.InvariantCulture)))));
}
