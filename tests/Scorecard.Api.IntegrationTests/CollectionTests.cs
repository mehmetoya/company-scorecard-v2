using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0006 AC-1, AC-2, AC-5: collecting a line, in whole or in part, and undoing it.</summary>
[Trait("Category", "Integration")]
public sealed class CollectionTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Finance_CollectsToday_LineIsCollected()
    {
        var job = await (await api.SignedInClientAsync(Seed.BoreasOwner)).NewJobAsync("10000", api.Installments(2));
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);

        await (await finance.CollectAsync(job.Id, job.Version, job.Lines[0].Id, api.Today(), "5000", "  Havale, dekont muhasebede ")).ReadCollectedAsync();
        var after = await finance.CollectedJobAsync(job.Id);

        var line = after.Lines[0];
        Assert.Equal((job.Lines[0].Id, "Collected", "5000.00", api.Month()), (line.Id, line.Status, line.Amount, line.Period));
        Assert.Equal((api.Today(), "Havale, dekont muhasebede", false), (line.CollectedOn!.Value, line.Note, line.IsRemainder));
        Assert.Equal("Murat", line.CollectedByName!.Split(' ')[0]);
        var waiting = after.Lines[1];
        Assert.Equal(("Waiting", null, null, null), (waiting.Status, waiting.CollectedOn, waiting.CollectedByName, waiting.Note));
        Assert.Equal((2, "10000.00", api.Today()), (after.Lines.Count, after.PlanTotal, after.Today));
    }

    [Fact]
    public async Task Collect_InvalidInput_IsAFieldError_NothingWritten()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var job = await (await api.SignedInClientAsync(Seed.BoreasOwner)).NewJobAsync("10000");
        var line = job.Lines[0].Id;
        var today = api.Today();
        (DateOnly? On, string? Amount, string? Note, string Field)[] cases =
        [
            (today.AddDays(1), "10000", null, "collectedOn"),
            (null, "10000", null, "collectedOn"),
            (new DateOnly(1999, 12, 31), "10000", null, "collectedOn"),
            (today, "10000.01", null, "amount"),
            (today, "0", null, "amount"),
            (today, "-1", null, "amount"),
            (today, "10.001", null, "amount"),
            (today, "", null, "amount"),
            (today, "10000", new string('a', 501), "note"),
        ];

        foreach (var (on, amount, note, field) in cases)
        {
            var response = await finance.CollectAsync(job.Id, job.Version, line, on, amount, note);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal([field], (await response.FieldErrorsAsync()).Keys);
        }

        var tooMuch = await finance.CollectAsync(job.Id, job.Version, line, today, "10000.01");
        Assert.Equal(["Tutar satırdan büyük olamaz; en çok ₺10.000,00."], (await tooMuch.FieldErrorsAsync())["amount"]);
        Assert.Equivalent(job, await finance.JobAsync(job.Id), strict: true);
        await (await finance.CollectAsync(job.Id, job.Version, line, today, "10000", new string('a', 500))).ReadCollectedAsync();
    }

    [Fact]
    public async Task Collect_TodayIsTheOrganizationsDay()
    {
        // 22:30 UTC on 31 December is already 1 January in Istanbul.
        api.MoveTo(new DateTime(2027, 1, 1, 1, 30, 0));
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("1000");

        var tomorrow = await owner.CollectAsync(job.Id, job.Version, job.Lines[0].Id, new DateOnly(2027, 1, 2), "1000");
        var today = await (await owner.CollectAsync(job.Id, job.Version, job.Lines[0].Id, new DateOnly(2027, 1, 1), "1000")).ReadCollectedAsync();

        Assert.Equal(["collectedOn"], (await tomorrow.FieldErrorsAsync()).Keys);
        Assert.Equal(new DateOnly(2027, 1, 1), today.Lines[0].CollectedOn);
    }

    [Fact]
    public async Task Collect_Part_StoresLinkedRemainderInSameMonth()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("20000", api.Installments(2));

        await owner.CollectedAsync(api, job, "4000.50");
        var after = await owner.CollectedJobAsync(job.Id);

        Assert.Equal(
            [
                (api.Month(), "4000.50", "Collected", false),
                (api.Month(), "5999.50", "Waiting", true),
                (api.Month(1), "10000.00", "Waiting", false),
            ],
            after.Lines.Select(l => (l.Period, l.Amount, l.Status, l.IsRemainder)));
        Assert.Equal(("20000.00", "20000.00"), (after.ContractAmount, after.PlanTotal));

        // The owner can still edit the plan around the split: the undone original may leave it.
        var undone = await (await owner.UndoCollectionAsync(job.Id, after.Version, after.Lines[0].Id)).ReadCollectedAsync();
        var rest = undone.Lines.Single(l => l.IsRemainder);
        var edited = await (await owner.PutPlanAsync(job.Id, undone.Version, (rest.Id, api.Month(), "20000"))).ReadCollectedAsync();
        Assert.Equal((rest.Id, "20000.00", false), (Assert.Single(edited.Lines).Id, edited.Lines[0].Amount, edited.Lines[0].IsRemainder));
    }

    [Fact]
    public async Task Undo_LastMonthsCollection_LeavesTheActual()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("10000");
        await owner.CollectedAsync(api, job, "4000.50");
        api.MoveTo(new DateTime(2027, 1, 15, 12, 0, 0));
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var before = await finance.CollectedJobAsync(job.Id);
        Assert.Equal("4000.50", await finance.ActualOfAsync("2026-12"));

        var after = await (await finance.UndoCollectionAsync(job.Id, before.Version, before.Lines.Single(l => l.Status == "Collected").Id)).ReadCollectedAsync();

        Assert.Equal(["4000.50", "5999.50"], after.Lines.Select(l => l.Amount).Order(StringComparer.Ordinal));
        Assert.All(after.Lines, l => Assert.Equal(("Waiting", 15, null, null, null), (l.Status, l.DaysOverdue, l.CollectedOn, l.CollectedByName, l.Note)));
        Assert.Equal("10000.00", after.PlanTotal);
        Assert.Equal("0.00", await finance.ActualOfAsync("2026-12"));
        var waiting = await finance.UndoCollectionAsync(job.Id, after.Version, after.Lines[0].Id);
        Assert.Equal((HttpStatusCode.Conflict, "line_not_collected"), (waiting.StatusCode, await waiting.CodeAsync()));
    }

    [Fact]
    public async Task ClosedJob_RefusesCollectAndUndo()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var completed = await owner.CollectedAsync(api, await owner.NewJobAsync("1000"));
        await (await owner.CompleteJobAsync(completed.Id, completed.Version)).ReadJobAsync();
        var cancelled = await owner.CollectedAsync(api, await owner.NewJobAsync("1000"), "400");
        await (await owner.CancelJobAsync(cancelled.Id, cancelled.Version)).ReadJobAsync();

        foreach (var id in new[] { completed.Id, cancelled.Id })
        {
            var job = await owner.CollectedJobAsync(id);
            var undo = await owner.UndoCollectionAsync(id, job.Version, job.Lines.Single(l => l.Status == "Collected").Id);
            Assert.Equal((HttpStatusCode.Conflict, "job_closed"), (undo.StatusCode, await undo.CodeAsync()));
            var collect = await owner.CollectAsync(id, job.Version, job.Lines[^1].Id, api.Today(), "1");
            Assert.Equal((HttpStatusCode.Conflict, "job_closed"), (collect.StatusCode, await collect.CodeAsync()));
            Assert.Equivalent(job, await owner.CollectedJobAsync(id), strict: true);
        }
    }
}
