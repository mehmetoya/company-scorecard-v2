using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0008 AC-8 (R-6): a change made from an old version is refused and writes nothing.</summary>
[Trait("Category", "Integration")]
public sealed class ExpenseConcurrencyTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task StaleEditOrDelete_IsRefused()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var stale = await finance.NewExpenseAsync("2026-12-01", "Kira", "18000");

        // The test clock stands still: the version moves although no value differs.
        var current = await (await finance.PutExpenseAsync(stale.Id, stale.Version, stale.Form())).ReadExpenseAsync();
        Assert.NotEqual(stale.Version, current.Version);

        foreach (var response in new[] { await finance.PutExpenseAsync(stale.Id, stale.Version, stale.Form() with { Amount = "1" }), await finance.DeleteExpenseAsync(stale.Id, stale.Version) })
        {
            Assert.Equal((HttpStatusCode.Conflict, "expense_changed"), (response.StatusCode, await response.CodeAsync()));
            Assert.Contains("Gider bu arada değişti; sayfayı yenileyip tekrar deneyin.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await finance.DeleteExpenseAsync(stale.Id, null)).StatusCode);
        Assert.Equal(current, await finance.ExpenseAsync(stale.Id));
    }

    [Fact]
    public async Task ParallelEdits_OneWins()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasOwner);
        var tabB = await api.SignedInClientAsync(Seed.BoreasFinance);

        for (var round = 0; round < 5; round++)
        {
            var expense = await tabA.NewExpenseAsync("2026-12-01", "Kira", "18000");

            var responses = await Task.WhenAll(
                tabA.PutExpenseAsync(expense.Id, expense.Version, expense.Form() with { Amount = "111" }),
                tabB.PutExpenseAsync(expense.Id, expense.Version, expense.Form() with { Amount = "222" }));

            var winner = await Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK).ReadExpenseAsync();
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
            Assert.Equal((HttpStatusCode.Conflict, "expense_changed"), (loser.StatusCode, await loser.CodeAsync()));
            Assert.Equal(winner, await tabA.ExpenseAsync(expense.Id));
        }
    }

    [Fact]
    public async Task EditRacingDelete_NeverLeavesAHalf()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasOwner);
        var tabB = await api.SignedInClientAsync(Seed.BoreasFinance);

        for (var round = 0; round < 5; round++)
        {
            var expense = await tabA.NewExpenseAsync("2026-12-01", "Kira", "18000");

            var responses = await Task.WhenAll(
                tabA.PutExpenseAsync(expense.Id, expense.Version, expense.Form() with { Amount = "111" }),
                tabB.DeleteExpenseAsync(expense.Id, expense.Version));

            // The loser is told: changed in the meantime, or already gone.
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound);
            var left = await tabA.GetAsync($"/api/expenses/{expense.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(responses[0].StatusCode == HttpStatusCode.OK ? HttpStatusCode.OK : HttpStatusCode.NotFound, left.StatusCode);
        }
    }
}
