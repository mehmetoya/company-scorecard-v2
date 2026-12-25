using System.Net;
using System.Text.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class ScorecardTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task GetScorecard_EmptyTenant_ReturnsZeroAggregatesForCurrentQuarter()
    {
        var client = await api.SignedInClientAsync(Seed.BoreasOwner);

        // The seed has open quotes since spec 0003 and the scorecard counts them since spec 0004:
        // close them first, so the tenant is as empty as this test's name says.
        foreach (var quote in (await client.PipelineAsync("?status=open")).Items)
        {
            await (await client.CloseAsync(quote.Id, quote.Version, "Abandoned")).ReadQuoteAsync();
        }

        using var doc = JsonDocument.Parse(await client.GetStringAsync("/api/scorecard", TestContext.Current.CancellationToken));
        var s = doc.RootElement;

        Assert.Equal(Seed.BoreasName, s.GetProperty("organizationName").GetString());
        Assert.Equal("2026 Q4", s.GetProperty("quarterLabel").GetString());
        Assert.Equal("2026-12", s.GetProperty("month").GetString());
        Assert.Equal(JsonValueKind.Null, s.GetProperty("quarterTarget").ValueKind);
        foreach (var money in new[] { "quarterActual", "openPipeline", "monthIncome", "monthExpense", "monthNet", "overdue" })
        {
            Assert.Equal("0.00", s.GetProperty(money).GetString());
        }

        Assert.Equal(0, s.GetProperty("openQuoteCount").GetInt32());
        Assert.Equal(0, s.GetProperty("overdueCount").GetInt32());
        var months = s.GetProperty("lastSixMonths").EnumerateArray().Select(m => m.GetProperty("period").GetString()).ToArray();
        Assert.Equal(["2026-07", "2026-08", "2026-09", "2026-10", "2026-11", "2026-12"], months);
        Assert.Empty(s.GetProperty("overdueItems").EnumerateArray());
        Assert.Empty(s.GetProperty("expenseBreakdown").EnumerateArray());
    }

    [Fact]
    public async Task GetScorecard_UtcEveningOfLastDay_UsesOrganizationTimeZone()
    {
        api.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero));
        var client = await api.SignedInClientAsync(Seed.BoreasOwner);

        using var doc = JsonDocument.Parse(await client.GetStringAsync("/api/scorecard", TestContext.Current.CancellationToken));

        Assert.Equal("2027-01", doc.RootElement.GetProperty("month").GetString());
        Assert.Equal("2027 Q1", doc.RootElement.GetProperty("quarterLabel").GetString());
    }

    [Fact]
    public async Task OpenPipeline_EqualsOwnersPipeline_ForEveryRole()
    {
        // Spec 0004 AC-3: a draft, a sent quote and one whose open revision changed the amount.
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = await owner.OpenPipelineAsync();
        await owner.DraftAsync(api, "100000");
        await (await api.SignedInClientAsync(Seed.BoreasSales)).SentAsync(api, "200000");
        var revised = await owner.SentAsync(api, "300000");
        await (await owner.AddRevisionAsync(revised.Id, revised.Version, "250000", api.Today().AddDays(30))).ReadQuoteAsync();

        var pipeline = (await owner.PipelineAsync()).Summary;

        Assert.Equal(Amount(before.Total) + 550_000m, Amount(pipeline.OpenTotal));
        Assert.Equal(before.Count + 3, pipeline.OpenCount);
        foreach (var email in new[] { Seed.BoreasOwner, Seed.BoreasSales, Seed.BoreasFinance, Seed.BoreasViewer })
        {
            Assert.Equal((pipeline.OpenTotal, pipeline.OpenCount), await (await api.SignedInClientAsync(email)).OpenPipelineAsync());
        }
    }

    [Theory]
    [InlineData("Won", null)]
    [InlineData("Lost", "Price")]
    [InlineData("Abandoned", null)]
    public async Task ClosedQuote_LeavesTheOpenPipeline(string outcome, string? lossReason)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = await owner.OpenPipelineAsync();
        var sent = await owner.SentAsync(api, "200000");
        Assert.Equal(before.Count + 1, (await owner.OpenPipelineAsync()).Count);

        await (await owner.CloseAsync(sent.Id, sent.Version, outcome, lossReason)).ReadQuoteAsync();

        Assert.Equal(before, await owner.OpenPipelineAsync());
    }

    private static decimal Amount(string money) => decimal.Parse(money, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task GetScorecard_WithoutToken_Returns401()
    {
        var response = await api.CreateHttpsClient().GetAsync("/api/scorecard", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
