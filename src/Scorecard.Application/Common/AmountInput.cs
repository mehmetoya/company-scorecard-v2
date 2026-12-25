using System.Globalization;

namespace Scorecard.Application.Common;

/// <summary>An amount that may carry kuruş, as the web sends it: "33333.33" (docs/conventions.md, Data rules).</summary>
public static class AmountInput
{
    private const decimal Limit = 1_000_000_000_000m;

    public static decimal? Parse(string? text) =>
        decimal.TryParse((text ?? string.Empty).Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>The first broken rule of an amount, or null when it is a positive amount in whole kuruş.</summary>
    public static string? Check(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "Tutar girin.";
        }

        return Parse(text) switch
        {
            null => "Tutar sayı olmalı.",
            <= 0m => "Tutar 0'dan büyük olmalı.",
            >= Limit => "Tutar çok büyük.",
            { } value when value * 100m != decimal.Truncate(value * 100m) => "Tutarda en çok iki kuruş hanesi olabilir.",
            _ => null,
        };
    }
}
