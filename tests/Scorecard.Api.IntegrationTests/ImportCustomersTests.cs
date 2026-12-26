using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0012 AC-1, AC-2, AC-3 for customers.</summary>
[Trait("Category", "Integration")]
public sealed class ImportCustomersTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preview_WritesNothing_SavedCustomersAreListedWithTheirTags()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var before = await sales.CustomersAsync();
        var file = ImportCalls.Customers(
            ["Ilgaz Mobilya", "Ece Yılmaz", "ece@ilgaz.example", "0312 555 01 01", "sanayi, bayi, SANAYİ"],
            ["Kıvanç Gıda", null, null, 5321234567, null]);

        var preview = await sales.PreviewAsync("customers", file);

        Assert.False(preview.Saved);
        Assert.Equal((2, 0, 0), preview.Counts);
        Assert.Null(preview.NewTotal);
        Assert.Equal([2, 3], preview.Rows.Select(r => r.Row));
        Assert.Equal(["Ilgaz Mobilya", "Ece Yılmaz", "ece@ilgaz.example", "0312 555 01 01", "sanayi, bayi"], preview.Rows[0].Cells);
        Assert.Equal(before.Count, (await sales.CustomersAsync()).Count);

        var saved = await sales.ImportAsync("customers", file);

        Assert.True(saved.Saved);
        Assert.Equal((2, 0, 0), saved.Counts);
        var customers = await sales.CustomersAsync();
        Assert.Equal(before.Count + 2, customers.Count);
        var ilgaz = customers.Single(c => c.Title == "Ilgaz Mobilya");
        Assert.Equal(("Ece Yılmaz", "ece@ilgaz.example", "0312 555 01 01"), (ilgaz.ContactName, ilgaz.Email, ilgaz.Phone));
        Assert.Equal(["sanayi", "bayi"], ilgaz.Tags);
        // A phone number Excel turned into a number is taken as it was written.
        Assert.Equal("5321234567", customers.Single(c => c.Title == "Kıvanç Gıda").Phone);
        await using var db = api.DbOf(DevSeed.BoreasId);
        var log = Assert.Single(await db.EventLog.Where(e => e.EventType == "import.completed" && e.After == "customers: 2 added, 0 skipped").ToListAsync(Ct));
        Assert.Equal(("Import", await sales.UserIdAsync()), (log.EntityType, log.ActorUserId));
    }

    [Fact]
    public async Task Errors_NameRowColumnAndValue_AndNothingIsSaved()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = await owner.CustomersAsync();
        var file = ImportCalls.Customers(
            ["Doğru Satır", null, null, null, null],
            [null, "Ece Yılmaz", "e-posta değil", null, null],
            ["Çok Etiketli", null, null, null, string.Join(',', Enumerable.Range(1, 11))]);

        var preview = await owner.PreviewAsync("customers", file);
        var saved = await owner.ImportAsync("customers", file);

        ImportErrorDto[] expected =
        [
            new(3, "A", "Unvan", "", "Unvan girin."),
            new(3, "C", "E-posta", "e-posta değil", "Geçerli bir e-posta girin."),
            new(4, "E", "Etiketler", "1,2,3,4,5,6,7,8,9,10,11", "En çok 10 etiket eklenebilir."),
        ];
        Assert.Equal(expected, preview.Errors);
        Assert.Equal(expected, saved.Errors);
        Assert.Equal((false, 3), (saved.Saved, saved.ErrorCount));
        Assert.Empty(saved.Rows);
        Assert.Equal(before.Count, (await owner.CustomersAsync()).Count);
    }

    [Fact]
    public async Task TitleTwiceInTheFile_NamesTheFirstRow()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var fresh = await owner.PreviewAsync("customers", ImportCalls.Customers(["Işık Yapı"], ["Başka"], [" IŞIK YAPI "]));
        // Both rows of a customer that is registered are skipped: neither would be saved.
        var known = await owner.PreviewAsync("customers", ImportCalls.Customers(["Vega Lojistik"], ["VEGA LOJİSTİK"]));

        // A row with another problem still counts, on either side of the pair; a registered title is no problem.
        var broken = await owner.PreviewAsync("customers", ImportCalls.Customers(
            ["Kaya Yapı", null, "yanlış"], ["Kaya Yapı"], ["Kaya Yapı", null, "yanlış"], ["Vega Lojistik", null, "yanlış"], ["Vega Lojistik"], [null, null, "yanlış"], [null, null, "yanlış"]));

        Assert.Equal([new ImportErrorDto(4, "A", "Unvan", " IŞIK YAPI ", "Bu unvan 2. satırda da var.")], fresh.Errors);
        Assert.Equal(
            [(2, "C"), (3, "A"), (4, "A"), (4, "C"), (5, "C"), (7, "A"), (7, "C"), (8, "A"), (8, "C")],
            broken.Errors.Select(e => (e.Row, e.Column)));
        Assert.Equal("Bu unvan 2. satırda da var.", broken.Errors[2].Message);
        Assert.Equal((0, 2, 0), known.Counts);
    }

    [Fact]
    public async Task KnownCustomer_IsSkipped_AndNotChanged()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = (await owner.CustomersAsync()).Single(c => c.Title == "Vega Lojistik");
        var file = ImportCalls.Customers(["vega lojistik", "Başka Kişi", "baska@vega.example", "1", "yeni"], ["Poyraz Enerji"]);

        var saved = await owner.ImportAsync("customers", file);
        var again = await owner.ImportAsync("customers", file);

        Assert.Equal((1, 1, 0), saved.Counts);
        Assert.Equal([2], saved.SkippedRows);
        Assert.Equal([true, false], saved.Rows.Select(r => r.Skipped));
        Assert.Equal((false, 0, 2), (again.Saved, again.NewCount, again.SkippedCount));
        var after = (await owner.CustomersAsync()).Single(c => c.Title == "Vega Lojistik");
        Assert.Equal(before with { Tags = [] }, after with { Tags = [] });
        Assert.Empty(after.Tags);
        Assert.Single(await owner.CustomersAsync(), c => c.Title == "Poyraz Enerji");
    }
}
