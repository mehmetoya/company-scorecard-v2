using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0008 AC-8 (R-6, BR-10, BR-14): every change is logged with its values and its actor.</summary>
[Trait("Category", "Integration")]
public sealed class ExpenseEventLogTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryChange_IsLogged_WithBeforeAfterActor()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var (financeId, ownerId) = (await finance.UserIdAsync(), await owner.UserIdAsync());
        var start = api.Clock.GetUtcNow();

        var added = await finance.NewMonthlyAsync("2026-01-01", "Kira", "18000", null, "Ofis kirası");
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var edited = await (await owner.PutExpenseAsync(added.Id, added.Version, added.Form() with { Amount = "19500.50", LastMonth = "2027-06", CategoryId = await owner.CategoryIdAsync("Diğer") })).ReadExpenseAsync();
        await owner.PutExpenseAsync(added.Id, edited.Version, edited.Form() with { Amount = "0" });
        await owner.PutExpenseAsync(added.Id, added.Version, added.Form());
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await finance.DeleteExpenseAsync(added.Id, edited.Version);

        const string First = "2026-01-01 Kira 18000.00 monthly: Ofis kirası";
        const string Second = "2026-01-01 Diğer 19500.50 monthly until 2027-06: Ofis kirası";
        Assert.Equal(
            [
                ("Expense", "expense.added", null, First, financeId, start),
                ("Expense", "expense.edited", First, Second, ownerId, start.AddMinutes(1)),
                ("Expense", "expense.deleted", Second, null, financeId, start.AddMinutes(2)),
            ],
            await EventsAsync(added.Id));
    }

    [Fact]
    public async Task AddedCategory_IsLogged_RefusedOneIsNot()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);

        await finance.PostCategoryAsync("Yakıt");
        await finance.PostCategoryAsync("YAKIT");

        var log = Assert.Single(await EventsAsync(await finance.CategoryIdAsync("Yakıt")));
        Assert.Equal(("ExpenseCategory", "expense_category.added", null, "Yakıt"), (log.Entity, log.Type, log.Before, log.After));
        await using var db = api.Db(DevSeed.BoreasId);
        Assert.Equal(1, await db.EventLog.CountAsync(e => e.EventType == "expense_category.added", Ct));
    }

    private async Task<List<(string Entity, string Type, string? Before, string? After, Guid Actor, DateTimeOffset At)>> EventsAsync(Guid id)
    {
        await using var db = api.Db(DevSeed.BoreasId);
        var events = await db.EventLog.Where(e => e.EntityId == id).OrderBy(e => e.OccurredAt).ToListAsync(Ct);
        return [.. events.Select(e => (e.EntityType, e.EventType, e.Before, e.After, e.ActorUserId, e.OccurredAt))];
    }
}
