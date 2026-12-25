using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0005 AC-1 (R-1, BR-11). A fresh database per test: each needs the organization's first job.</summary>
[Trait("Category", "Integration")]
public sealed class JobNumberingTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task FirstJob_GetsIs001_ThenIs002()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var first = await owner.NewJobAsync("1000");
        var sent = await owner.SentAsync(api);
        var second = await (await owner.WinAsync(sent)).ReadWonAsync();

        Assert.Equal("İŞ-001", first.Number);
        Assert.Equal("İŞ-002", second.Job?.Number);
    }

    [Fact]
    public async Task ParallelOpens_GetDistinctNumbers()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = await owner.NewCustomerAsync("Paralel A.Ş.");

        // The very first number too: the counter row does not exist yet.
        var jobs = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i => await (await owner.PostJobAsync(customer.Id, $"İş {i}", "1000")).ReadJobAsync()));

        Assert.Equal(Enumerable.Range(1, 8).Select(i => $"İŞ-00{i}"), jobs.Select(j => j.Number).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task OtherTenant_DoesNotShareSequence()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);

        await boreas.NewJobAsync("1000");
        var neighbor = await kuzey.NewJobAsync("1000");
        var next = await boreas.NewJobAsync("1000");

        Assert.Equal(("İŞ-001", "İŞ-002"), (neighbor.Number, next.Number));
    }

    [Fact]
    public async Task NewYear_DoesNotResetSequence()
    {
        await (await api.SignedInClientAsync(Seed.BoreasOwner)).NewJobAsync("1000");
        api.MoveTo(new DateTime(2027, 1, 1, 0, 0, 30));
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var next = await owner.NewJobAsync("1000");

        Assert.Equal(("İŞ-002", "2027-01"), (next.Number, next.FirstMonth));
    }

    [Fact]
    public async Task RefusedJob_TakesNoNumber()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = await owner.NewCustomerAsync("Bölünmez Ltd.");

        var refused = await owner.PostJobAsync(customer.Id, "Kuruş", "0.02", api.Installments(3));
        var next = await owner.NewJobAsync("1000");

        Assert.Equal(["amount"], (await refused.FieldErrorsAsync()).Keys);
        Assert.Equal("İŞ-001", next.Number);
    }
}
