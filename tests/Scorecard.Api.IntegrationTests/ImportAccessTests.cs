using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0012 AC-6 and AC-7: who may import, how often, and into which organization.</summary>
[Trait("Category", "Integration")]
public sealed class ImportAccessTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("customers", Seed.BoreasFinance)]
    [InlineData("quotes", Seed.BoreasFinance)]
    [InlineData("expenses", Seed.BoreasSales)]
    [InlineData("customers", Seed.BoreasViewer)]
    [InlineData("quotes", Seed.BoreasViewer)]
    [InlineData("expenses", Seed.BoreasViewer)]
    public async Task OnlyTheAllowedRoles_ReachTemplatePreviewAndSave(string kind, string refused)
    {
        var client = await api.SignedInClientAsync(refused);
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        // Not a workbook: were it read before the role is checked, the answer would be 400.
        var file = "değil"u8.ToArray();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/import/{kind}/template", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostFileAsync(kind + "/preview", file)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostFileAsync(kind, file)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/import/{kind}/template", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostFileAsync(kind, file)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateHttpsClient().PostFileAsync(kind, file)).StatusCode);
    }

    [Fact]
    public async Task NeighborsCustomerCategoryAndUser_AreUnknown()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        (await kuzey.PostCategoryAsync("Kuzeyin Kategorisi")).EnsureSuccessStatusCode();
        var quotes = ImportCalls.Quotes(
            ["Meridyen Tarım", "Komşunun müşterisi", "100", "15.01.2027"],
            ["Vega Lojistik", "Komşunun kullanıcısı", "100", "15.01.2027", null, Seed.KuzeySales]);
        var expenses = ImportCalls.Expenses(["01.12.2026", "Kuzeyin Kategorisi", "100"]);

        var quoteErrors = (await boreas.ImportAsync("quotes", quotes)).Errors;
        var expenseErrors = (await boreas.ImportAsync("expenses", expenses)).Errors;

        Assert.Equal([(2, "A"), (3, "F")], quoteErrors.Select(e => (e.Row, e.Column)));
        Assert.Equal([(2, "B")], expenseErrors.Select(e => (e.Row, e.Column)));
        // The same rows are right in the neighbor's own organization.
        Assert.Equal((2, 0, 0), (await kuzey.PreviewAsync("quotes", quotes)).Counts);
        Assert.Equal((1, 0, 0), (await kuzey.PreviewAsync("expenses", expenses)).Counts);
    }

    [Fact]
    public async Task TwoTenants_ImportTheSameFile_Apart()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        (string Kind, byte[] File)[] files =
        [
            ("customers", ImportCalls.Customers(["Ortak Müşteri"])),
            ("quotes", ImportCalls.Quotes(["Ortak Müşteri", "Ortak teklif", "777", "15.01.2027"])),
            ("expenses", ImportCalls.Expenses(["01.12.2026", "Kira", "777", "Ortak gider"])),
        ];

        foreach (var (kind, file) in files)
        {
            Assert.Equal((1, 0, 0), (await boreas.ImportAsync(kind, file)).Counts);
            // The first organization's rows are not "already imported" here.
            Assert.Equal((1, 0, 0), (await kuzey.ImportAsync(kind, file)).Counts);
        }

        var mine = Assert.Single((await boreas.PipelineAsync()).Items, q => q.Title == "Ortak teklif");
        var theirs = Assert.Single((await kuzey.PipelineAsync()).Items, q => q.Title == "Ortak teklif");
        Assert.Equal(("Selim Boreas", "Kerem Kuzey"), (mine.ResponsibleName, theirs.ResponsibleName));
        Assert.NotEqual(mine.CustomerId, theirs.CustomerId);
        Assert.Equal(HttpStatusCode.NotFound, (await boreas.GetAsync($"/api/quotes/{theirs.Id}", Ct)).StatusCode);
        Assert.Single((await boreas.ExpensesAsync("2026-12")).Items, e => e.Description == "Ortak gider");
        Assert.Single((await kuzey.ExpensesAsync("2026-12")).Items, e => e.Description == "Ortak gider");
    }

    [Fact]
    public async Task UploadsHaveTheirOwnLimit()
    {
        await using var limited = new LimitedApi();
        await limited.InitializeAsync();
        var owner = await limited.SignedInClientAsync(Seed.BoreasOwner);
        var file = ImportCalls.Customers(["Ilgaz Mobilya"]);
        await owner.PreviewAsync("customers", file);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostFileAsync("quotes/preview", file)).StatusCode);

        var refused = await owner.PostFileAsync("customers", file);

        Assert.Equal((HttpStatusCode.TooManyRequests, "rate_limited"), (refused.StatusCode, await refused.CodeAsync()));
        Assert.True(refused.Headers.Contains("Retry-After"));
        // Everything else goes on, and so does a colleague.
        Assert.DoesNotContain(await owner.CustomersAsync(), c => c.Title == "Ilgaz Mobilya");
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/import/customers/template", Ct)).StatusCode);
        Assert.Equal((1, 0, 0), (await (await limited.SignedInClientAsync(Seed.BoreasSales)).PreviewAsync("customers", file)).Counts);
    }

    private sealed class LimitedApi : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["Api:ImportPermitLimit"] = "2",
            ["Api:UserWindow"] = "00:10:00",
        };
    }
}
