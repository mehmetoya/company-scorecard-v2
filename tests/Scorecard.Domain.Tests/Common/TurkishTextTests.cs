using Scorecard.Domain.Common;
using Scorecard.Domain.Customers;

namespace Scorecard.Domain.Tests.Common;

public sealed class TurkishTextTests
{
    [Theory]
    [InlineData("IŞIK Yapı", "ışık yapı")]
    [InlineData("İSTANBUL", "istanbul")]
    [InlineData("  Vega Lojistik ", "vega lojistik")]
    [InlineData("VEGA", "vega")]
    public void Fold_TurkishRules_LowersAndTrims(string input, string expected)
    {
        Assert.Equal(expected, TurkishText.Fold(input));
    }

    [Fact]
    public void Fold_DottedAndDotlessI_StayDistinct()
    {
        // "ISIK" (dotless I) is "ısık", not "isik": the invariant culture would merge the two letters.
        Assert.NotEqual(TurkishText.Fold("ISIK"), TurkishText.Fold("İSİK"));
        Assert.Equal("ısık", TurkishText.Fold("ISIK"));
    }

    [Fact]
    public void CustomerKey_CaseAndSurroundingSpace_AreTheSameTitle()
    {
        Assert.Equal(Customer.KeyOf("Vega Lojistik"), Customer.KeyOf(" vega lojistik "));
        Assert.Equal(Customer.KeyOf("IŞIK Yapı"), Customer.KeyOf("ışık yapı"));
    }

    [Fact]
    public void ContainsPattern_LikeWildcards_AreEscaped()
    {
        Assert.Equal("%ışık%", TurkishText.ContainsPattern(" IŞIK "));
        Assert.Equal(@"%100\%\_a\\b%", TurkishText.ContainsPattern(@"100%_A\b"));
    }
}
