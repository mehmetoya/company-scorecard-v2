using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0005 AC-5 (R-6, BR-12): the owner rewrites the waiting lines; the total never drifts.</summary>
[Trait("Category", "Integration")]
public sealed class JobPlanTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Edit_EqualTotal_Saved()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("100000", api.Installments(3));

        var edited = await (await owner.PutPlanAsync(
            job.Id,
            job.Version,
            (job.Lines[0].Id, api.Month(), "50000.50"),
            (null, api.Month(5), "49999.49"),
            (null, api.Month(5), "0.01"))).ReadJobAsync();

        Assert.Equal([api.Month(), api.Month(5), api.Month(5)], edited.Lines.Select(l => l.Period));
        Assert.Equal(["0.01", "49999.49", "50000.50"], edited.Lines.Select(l => l.Amount).Order(StringComparer.Ordinal));
        Assert.Equal(job.Lines[0].Id, edited.Lines[0].Id);
        Assert.True(edited.PlanEdited);
        Assert.Equal("100000.00", edited.PlanTotal);
        Assert.NotEqual(job.Version, edited.Version);
        Assert.Equal(edited.Plan(), (await owner.JobAsync(job.Id)).Plan());
    }

    [Theory]
    [InlineData("66666.66", "₺0,01 eksik")]
    [InlineData("66666.68", "₺0,01 fazla")]
    public async Task Edit_OffByOneKurus_NotSaved(string second, string difference)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("100000", api.Installments(3));

        var response = await owner.PutPlanAsync(job.Id, job.Version, (job.Lines[0].Id, api.Month(), "33333.33"), (null, api.Month(1), second));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(difference, (await response.FieldErrorsAsync())["lines"][0], StringComparison.Ordinal);
        Assert.Equivalent(job, await owner.JobAsync(job.Id), strict: true);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-10")]
    [InlineData("1.005")]
    [InlineData("")]
    public async Task Edit_ZeroOrNegativeLine_Rejected(string amount)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("1000");

        var response = await owner.PutPlanAsync(job.Id, job.Version, (job.Lines[0].Id, api.Month(), "1000"), (null, "2027-13", amount));

        Assert.Equal(["lines[1].amount", "lines[1].period"], (await response.FieldErrorsAsync()).Keys.Order(StringComparer.Ordinal));
        Assert.Equal(job.Plan(), (await owner.JobAsync(job.Id)).Plan());
    }

    [Fact]
    public async Task Edit_CollectedLine_StaysAndCounts()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("100000", api.Installments(3));
        var collected = job.Lines[0];
        await api.MarkCollectedAsync(DevSeed.BoreasId, collected.Id);

        var touched = await owner.PutPlanAsync(job.Id, job.Version, (collected.Id, api.Month(), "33333.33"), (null, api.Month(3), "66666.67"));
        var ignored = await owner.PutPlanAsync(job.Id, job.Version, (null, api.Month(3), "100000"));
        var edited = await (await owner.PutPlanAsync(job.Id, job.Version, (null, api.Month(3), "66666.67"))).ReadJobAsync();

        Assert.Equal((HttpStatusCode.Conflict, "line_collected"), (touched.StatusCode, await touched.CodeAsync()));
        Assert.Contains("₺33.333,33 fazla", (await ignored.FieldErrorsAsync())["lines"][0], StringComparison.Ordinal);
        Assert.Equal([(api.Month(), "33333.33"), (api.Month(3), "66666.67")], edited.Plan());
        Assert.Equal((collected.Id, "Collected"), (edited.Lines[0].Id, edited.Lines[0].Status));
    }
}
