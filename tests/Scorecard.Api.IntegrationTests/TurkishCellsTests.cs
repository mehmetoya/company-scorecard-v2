using System.Globalization;
using Scorecard.Application.Common.Import;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Fast (no Integration trait). Spec 0012 AC-4 (R-6): what a text means, and that a doubtful one means nothing.</summary>
public sealed class TurkishCellsTests
{
    [Theory]
    [InlineData("31.12.2026", "2026-12-31")]
    [InlineData("31/12/2026", "2026-12-31")]
    [InlineData("2026-12-31", "2026-12-31")]
    [InlineData(" 1.2.2027 ", "2027-02-01")]
    [InlineData("31.12.26", null)]
    [InlineData("31.02.2027", null)]
    [InlineData("12/31/2026", null)]
    [InlineData("31-12-2026", null)]
    [InlineData("31.12.2026 10:00", null)]
    [InlineData("yarın", null)]
    public void Date(string text, string? expected) =>
        Assert.Equal(expected, TurkishCells.Date(text)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("1234,56", "1234.56")]
    [InlineData("1234,5", "1234.5")]
    [InlineData("₺1.234,56", "1234.56")]
    [InlineData("1.234,56 TL", "1234.56")]
    [InlineData("1.234.567", "1234567")]
    [InlineData("1.234", "1234")]
    [InlineData("-5", "-5")]
    [InlineData("0,05", "0.05")]
    [InlineData("1.5", null)]
    [InlineData("1,234.56", null)]
    [InlineData("1,234", null)]
    [InlineData("1.23,4", null)]
    [InlineData("12.34.567", null)]
    [InlineData("0.123", null)]
    [InlineData("1 234", null)]
    [InlineData("1e5", null)]
    [InlineData("١٢٣", null)]
    [InlineData("$100", null)]
    public void Amount(string text, string? expected) =>
        Assert.Equal(expected, TurkishCells.Amount(text)?.ToString(CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("06.2027", "2027-06")]
    [InlineData("6/2027", "2027-06")]
    [InlineData("2027-06", "2027-06")]
    [InlineData("13.2027", null)]
    [InlineData("0.2027", null)]
    [InlineData("06.27", null)]
    [InlineData("Haziran 2027", null)]
    public void Month(string text, string? expected) => Assert.Equal(expected, TurkishCells.Month(text)?.ToString());
}
