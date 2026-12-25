using System.Net;
using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0008 AC-6, AC-7: who reads and writes expenses, and only their own organization's.</summary>
[Trait("Category", "Integration")]
public sealed class ExpenseAccessTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Seed.BoreasOwner)]
    [InlineData(Seed.BoreasFinance)]
    public async Task OwnerAndFinance_ReadAndWrite(string email)
    {
        var client = await api.SignedInClientAsync(email);

        Assert.Equal(HttpStatusCode.Created, (await client.PostCategoryAsync("Kategori " + Guid.NewGuid().ToString("N")[..8])).StatusCode);
        var added = await client.NewExpenseAsync("2026-08-05", "Diğer", "100");
        var edited = await (await client.PutExpenseAsync(added.Id, added.Version, added.Form() with { Amount = "200" })).ReadExpenseAsync();
        Assert.Contains((await client.ExpensesAsync("2026-08")).Items, i => i.Id == added.Id && i.Amount == "200.00");
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteExpenseAsync(added.Id, edited.Version)).StatusCode);
    }

    [Theory]
    [InlineData(Seed.BoreasSales)]
    [InlineData(Seed.BoreasViewer)]
    public async Task SalesAndViewer_EveryExpenseRequestForbidden(string email)
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var client = await api.SignedInClientAsync(email);
        var expense = await finance.NewExpenseAsync("2026-07-05", "Kira", "18000");

        HttpResponseMessage[] responses =
        [
            await client.GetAsync("/api/expenses", Ct),
            await client.GetAsync($"/api/expenses/{expense.Id}", Ct),
            await client.GetAsync("/api/expense-categories", Ct),
            await client.PostCategoryAsync("Yetkisiz"),
            await client.PostExpenseAsync(expense.Form()),
            await client.PutExpenseAsync(expense.Id, expense.Version, expense.Form() with { Amount = "1" }),
            await client.DeleteExpenseAsync(expense.Id, expense.Version),
        ];

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal(expense, await finance.ExpenseAsync(expense.Id));
        Assert.DoesNotContain(await finance.CategoriesAsync(), c => c.Name == "Yetkisiz");
    }

    [Fact]
    public async Task NeighborCategory_IsNotFound_NothingWritten()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var kuzeysRent = await kuzey.CategoryIdAsync("Kira");
        var own = await boreas.NewExpenseAsync("2026-06-05", "Kira", "18000");
        await using var db = api.Db(DevSeed.BoreasId);
        var before = (await db.Expenses.CountAsync(Ct), await db.EventLog.CountAsync(Ct));

        HttpResponseMessage[] responses =
        [
            await boreas.PostExpenseAsync(own.Form() with { CategoryId = kuzeysRent }),
            await boreas.PutExpenseAsync(own.Id, own.Version, own.Form() with { CategoryId = kuzeysRent }),
            await boreas.GetAsync($"/api/expenses?month=2026-06&categoryId={kuzeysRent}", Ct),
        ];

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Equal(before, (await db.Expenses.CountAsync(Ct), await db.EventLog.CountAsync(Ct)));
        Assert.Equal(own, await boreas.ExpenseAsync(own.Id));
    }

    [Theory]
    [InlineData(Seed.BoreasSales)]
    [InlineData(Seed.BoreasViewer)]
    public async Task SalesAndViewer_SeeScorecardTotals_WithoutDescriptions(string email)
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        await finance.NewExpenseAsync("2026-12-10", "Pazarlama", "12000", "gizli-fuar");
        await finance.NewExpenseAsync("2027-03-15", "Pazarlama", "15000", "gizli-fuar");
        var reader = await api.SignedInClientAsync(email);

        var scorecard = await reader.GetStringAsync("/api/scorecard", Ct);
        var projection = await reader.GetStringAsync("/api/scorecard/projection", Ct);

        Assert.NotEqual("0.00", (await reader.ScorecardExpensesAsync()).MonthExpense);
        Assert.NotEqual("0.00", (await reader.ProjectionAsync()).TotalExpense);
        Assert.DoesNotContain("gizli-fuar", scorecard + projection, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NeighborExpenses_AreNotInListScorecardOrProjection()
    {
        // Two organizations of their own database: every total here is one side's alone.
        await using var own = new ApiFactory();
        await own.InitializeAsync();
        var boreas = await own.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await own.SignedInClientAsync(Seed.KuzeyOwner);
        await kuzey.NewMonthlyAsync("2026-12-01", "Kira", "700");
        await kuzey.NewJobAsync("900", own.OneTime(1));

        Assert.Equal(("700.00", "8400.00", "900.00"), (await SeenAsync(kuzey)));
        Assert.Equal(("0.00", "0.00", "0.00"), await SeenAsync(boreas));
        Assert.Empty((await boreas.ExpensesAsync("2026-12")).Items);
    }

    private static async Task<(string Month, string Projected, string Income)> SeenAsync(HttpClient client)
    {
        var projection = await client.ProjectionAsync();
        return ((await client.ScorecardExpensesAsync()).MonthExpense, projection.TotalExpense, projection.TotalIncome);
    }
}
