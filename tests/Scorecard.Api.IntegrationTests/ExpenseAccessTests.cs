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
}
