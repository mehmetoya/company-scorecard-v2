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
    public async Task GetScorecard_WithoutToken_Returns401()
    {
        var response = await api.CreateHttpsClient().GetAsync("/api/scorecard", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
