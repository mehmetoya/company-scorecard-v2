using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0007 AC-7 (R-6): of two people saving one year, one wins and nothing is half-written.</summary>
[Trait("Category", "Integration")]
public sealed class TargetConcurrencyTests : IAsyncLifetime
{
    private const int Rounds = 5;

    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task StaleVersion_IsRefused_NothingWritten()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var read = await (await owner.SaveTargetsAsync(null, TargetCalls.Months((1, "100")))).ReadTargetsAsync();

        // The clock stands still: the version must move although no timestamp does.
        var winner = await (await owner.SaveTargetsAsync(read.Version, TargetCalls.Months((1, "120")))).ReadTargetsAsync();
        Assert.NotEqual(read.Version, winner.Version);

        // A stale version, no version for a recorded year, a version for a year without a record.
        HttpResponseMessage[] refused =
        [
            await owner.SaveTargetsAsync(read.Version, TargetCalls.Months((1, "130"), (2, "7"))),
            await owner.SaveTargetsAsync(null, TargetCalls.Months((1, "130"))),
            await owner.SaveTargetsAsync(1, TargetCalls.Months((1, "130")), year: 2027),
        ];
        foreach (var response in refused)
        {
            await AssertChangedAsync(response);
        }

        Assert.Equivalent(winner, await owner.TargetsAsync(), strict: true);
        Assert.Null((await owner.TargetsAsync(2027)).Version);
    }

    [Fact]
    public async Task ParallelFirstSaves_OneWins()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasOwner);
        var tabB = await api.SignedInClientAsync(Seed.BoreasOwner);

        foreach (var year in new[] { 2025, 2026, 2027 })
        {
            await OneWinsAsync(
                tabA,
                tabA.SaveTargetsAsync(null, TargetCalls.Months((1, "100"), (2, "1")), year: year),
                tabB.SaveTargetsAsync(null, TargetCalls.Months((1, "200"), (3, "2")), year: year),
                year,
                historyBefore: 0);
        }
    }

    [Fact]
    public async Task ParallelSaves_OneWins()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasOwner);
        var tabB = await api.SignedInClientAsync(Seed.BoreasOwner);
        var current = await (await tabA.SaveTargetsAsync(null, TargetCalls.Months((1, "1")))).ReadTargetsAsync();

        for (var round = 1; round <= Rounds; round++)
        {
            // Different months on purpose: the year is saved as a whole, so these still collide.
            current = await OneWinsAsync(
                tabA,
                tabA.SaveTargetsAsync(current.Version, TargetCalls.Months((1, $"{round}00"), (2, null))),
                tabB.SaveTargetsAsync(current.Version, TargetCalls.Months((1, current.Months[0].Amount), (5, $"{round}50"))),
                2026,
                current.History.Count);
        }
    }

    private static async Task<TargetsDto> OneWinsAsync(HttpClient reader, Task<HttpResponseMessage> a, Task<HttpResponseMessage> b, int year, int historyBefore)
    {
        var responses = await Task.WhenAll(a, b);

        var winner = await Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK).ReadTargetsAsync();
        await AssertChangedAsync(Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK));
        var after = await reader.TargetsAsync(year);
        Assert.Equal(winner.Version, after.Version);
        Assert.Equal(winner.Months, after.Months);
        Assert.Equal(winner.History, after.History);
        Assert.True(after.History.Count > historyBefore);
        return after;
    }

    private static async Task AssertChangedAsync(HttpResponseMessage response)
    {
        Assert.Equal((HttpStatusCode.Conflict, "targets_changed"), (response.StatusCode, await response.CodeAsync()));
        Assert.Contains("Hedefler bu arada değişti; sayfayı yenileyip tekrar deneyin.", System.Text.RegularExpressions.Regex.Unescape(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)), StringComparison.Ordinal);
    }
}
