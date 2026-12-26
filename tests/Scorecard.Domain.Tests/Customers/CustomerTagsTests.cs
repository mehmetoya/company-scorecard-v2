using Scorecard.Domain.Customers;

namespace Scorecard.Domain.Tests.Customers;

/// <summary>Spec 0012 AC-9 (R-10): what a customer's tags may be.</summary>
public sealed class CustomerTagsTests
{
    [Fact]
    public void Normalize_TrimsDropsBlanksAndRepeats_ByTurkishCase()
    {
        var (tags, error) = CustomerTags.Normalize([" Işık ", "", null, "ışık", "bayi", "İHRACAT", "ihracat"]);

        Assert.Null(error);
        Assert.Equal(["Işık", "bayi", "İHRACAT"], tags);
    }

    [Fact]
    public void Normalize_Nothing_IsNoTags()
    {
        Assert.Empty(CustomerTags.Normalize(null).Tags);
        Assert.Null(CustomerTags.Normalize(null).Error);
    }

    [Fact]
    public void Normalize_TenTags_AreAccepted_OneMoreIsRefused()
    {
        var ten = Enumerable.Range(1, 10).Select(i => $"etiket {i}").ToList();

        Assert.Equal(ten, CustomerTags.Normalize(ten).Tags);
        Assert.Equal("too_many_tags", CustomerTags.Normalize([.. ten, "etiket 11"]).Error?.Code);
        // A repeat is not an eleventh tag.
        Assert.Null(CustomerTags.Normalize([.. ten, "ETİKET 1"]).Error);
    }

    [Fact]
    public void Normalize_LengthAndComma_AreChecked()
    {
        Assert.Null(CustomerTags.Normalize([new string('a', 30)]).Error);
        Assert.Equal("tag_too_long", CustomerTags.Normalize([new string('a', 31)]).Error?.Code);
        Assert.Equal("tag_has_comma", CustomerTags.Normalize(["sanayi,bayi"]).Error?.Code);
    }
}
