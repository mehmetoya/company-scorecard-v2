using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0007 AC-1…AC-3: a fiscal year of targets is saved, read back and summed.</summary>
[Trait("Category", "Integration")]
public sealed class TargetTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Save_ThenRead_KeepsZeroAndEmptyApart()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = await owner.TargetsAsync();
        Assert.Equal((2026, (uint?)null, (string?)null), (before.Year, before.Version, before.Total));
        Assert.Equal([2025, 2026, 2027], before.Years);

        await (await owner.SaveTargetsAsync(null, TargetCalls.Months((10, "150000"), (11, "0"), (12, "180000.00")))).ReadTargetsAsync();
        var after = await owner.TargetsAsync(2026);

        Assert.NotNull(after.Version);
        Assert.Equal(["2026-01", "2026-12"], new[] { after.Months[0].Period, after.Months[^1].Period });
        Assert.Equal([null, "150000.00", "0.00", "180000.00"], after.Months.Skip(8).Select(m => m.Amount));
        Assert.Equal((null, "330000.00"), (after.Quarters[2].MonthsTotal, after.Quarters[3].MonthsTotal));
        Assert.Equal("330000.00", after.Total);
    }

    [Theory]
    [InlineData("-1", "Hedef 0 ya da daha büyük olmalı.")]
    [InlineData("120000.50", "Hedef kuruşsuz, tam lira olmalı.")]
    [InlineData("yüz kırk", "Hedef sayı olmalı.")]
    [InlineData("120.000", "Hedef sayı olmalı.")]
    [InlineData("1000000000000", "Hedef çok büyük.")]
    [InlineData("99999999999999999999999999999999", "Hedef çok büyük.")]
    public async Task Save_InvalidAmount_IsRefusedOnItsField(string amount, string message)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var response = await owner.SaveTargetsAsync(null, TargetCalls.Months((1, "100"), (2, amount)), TargetCalls.Quarters((4, amount)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await response.FieldErrorsAsync();
        Assert.Equal(["months[1]", "quarters[3]"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.All(errors.Values, e => Assert.Equal([message], e));
        Assert.Null((await owner.TargetsAsync()).Version);
    }

    [Fact]
    public async Task Save_WrongNumberOfCells_IsRefused()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var response = await owner.SaveTargetsAsync(null, ["1", "2"], ["3"]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["months", "quarters"], (await response.FieldErrorsAsync()).Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Save_PastMonth_IsAllowed()
    {
        // BR-14: the clock is in December 2026; January and the whole last fiscal year stay open.
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var thisYear = await (await owner.SaveTargetsAsync(null, TargetCalls.Months((1, "100")))).ReadTargetsAsync();
        var lastYear = await (await owner.SaveTargetsAsync(null, TargetCalls.Months((6, "90")), year: 2025)).ReadTargetsAsync();

        Assert.Equal("100.00", thisYear.Months[0].Amount);
        Assert.Equal((2025, "2025-06", "90.00"), (lastYear.Year, lastYear.Months[5].Period, lastYear.Months[5].Amount));
    }

    [Fact]
    public async Task Year_OutsideTheList_IsRefused()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var read = await owner.GetAsync("/api/targets?year=2030", TestContext.Current.CancellationToken);
        var save = await owner.SaveTargetsAsync(null, TargetCalls.Months((1, "1")), year: 2030);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (read.StatusCode, save.StatusCode));
        Assert.True((await read.FieldErrorsAsync()).ContainsKey("year"));

        // A recorded year stays selectable when it is no longer next to the current one.
        await (await owner.SaveTargetsAsync(null, TargetCalls.Months((1, "1")), year: 2025)).ReadTargetsAsync();
        api.MoveTo(new DateTime(2028, 1, 1, 10, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        Assert.Equal([2025, 2027, 2028, 2029], (await owner.TargetsAsync()).Years);
        Assert.Equal("1.00", (await owner.TargetsAsync(2025)).Total);
    }

    [Fact]
    public async Task FiscalYearFromApril_FirstQuarterIsAprilToJune()
    {
        using (var scope = api.Services.CreateScope())
        {
            await using var db = new ScorecardDbContext(scope.ServiceProvider.GetRequiredService<DbContextOptions<ScorecardDbContext>>(), new OwnerOf(DevSeed.BoreasId));
            Assert.Equal(1, await db.Organizations.ExecuteUpdateAsync(u => u.SetProperty(o => o.FiscalYearStartMonth, 4), TestContext.Current.CancellationToken));
        }

        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var saved = await (await owner.SaveTargetsAsync(null, TargetCalls.Months((1, "1"), (2, "2"), (3, "4"), (9, "8"), (10, "16")))).ReadTargetsAsync();

        Assert.Equal(["2026-04", "2026-05", "2026-06"], saved.Months.Take(3).Select(m => m.Period));
        Assert.Equal("2027-03", saved.Months[^1].Period);
        Assert.Equal(["7.00", null, "8.00", "16.00"], saved.Quarters.Select(q => q.MonthsTotal));
        Assert.Equal("31.00", saved.Total);

        // December 2026 is the third quarter of that fiscal year; the scorecard agrees.
        var scorecard = await owner.ScorecardAsync();
        Assert.Equal(("2026 Q3", "8.00"), (scorecard.QuarterLabel, scorecard.QuarterTarget));
    }

    [Fact]
    public async Task ManualQuarter_DifferentFromMonths_IsSavedWithDifference()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var months = TargetCalls.Months((1, "100"), (2, "100"), (3, "120"), (4, "50"));

        var saved = await (await owner.SaveTargetsAsync(null, months, TargetCalls.Quarters((1, "321"), (2, "49"), (3, "10")))).ReadTargetsAsync();
        Assert.Equal(["1.00", "-1.00", "10.00", null], saved.Quarters.Select(q => q.Difference));
        Assert.Equal(["321.00", "49.00", "10.00", null], saved.Quarters.Select(q => q.Manual));
        Assert.Equal(["320.00", "50.00", null, null], saved.Quarters.Select(q => q.MonthsTotal));

        var equal = await (await owner.SaveTargetsAsync(saved.Version, months, TargetCalls.Quarters((1, "320")))).ReadTargetsAsync();
        Assert.All(equal.Quarters, q => Assert.Null(q.Difference));
    }
}
