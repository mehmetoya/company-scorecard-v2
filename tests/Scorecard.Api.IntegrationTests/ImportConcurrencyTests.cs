using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0012 AC-3 and AC-8: imports at the same time, and beside quotes opened by hand.</summary>
[Trait("Category", "Integration")]
public sealed class ImportConcurrencyTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const int Rounds = 5;

    [Fact]
    public async Task SameFile_ConfirmedTwiceAtOnce_IsSavedOnce()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasOwner);
        var tabB = await api.SignedInClientAsync(Seed.BoreasOwner);
        for (var round = 0; round < Rounds; round++)
        {
            var name = $"Tur {round}";
            (string Kind, byte[] File)[] files =
            [
                ("customers", ImportCalls.Customers([name], [name + " b"])),
                ("quotes", ImportCalls.Quotes([name, name, "100", "15.01.2027"], [name, name, "100", "15.01.2027"])),
                ("expenses", ImportCalls.Expenses(["01.12.2026", "Kira", "100", name], ["01.12.2026", "Kira", "100", name])),
            ];
            foreach (var (kind, file) in files)
            {
                var reports = await Task.WhenAll(tabA.ImportAsync(kind, file), tabB.ImportAsync(kind, file));

                Assert.Equal([(false, 0, 2), (true, 2, 0)], reports.Select(r => (r.Saved, r.NewCount, r.SkippedCount)).Order());
            }

            Assert.Equal(2, (await tabA.CustomersAsync()).Count(c => c.Title.StartsWith(name, StringComparison.Ordinal)));
            Assert.Equal(2, (await tabA.PipelineAsync()).Items.Count(q => q.Title == name));
            Assert.Equal(2, (await tabA.ExpensesAsync("2026-12")).Items.Count(e => e.Description == name));
        }
    }

    [Fact]
    public async Task NumbersStayUnique_WhileAQuoteIsOpenedByHand()
    {
        // Kuzey's counter alone; and in January nobody has opened the year's row yet.
        var owner = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var sales = await api.SignedInClientAsync(Seed.KuzeySales);
        var customer = (await owner.CustomersAsync())[0];
        var before = (await owner.PipelineAsync()).Items.Count;
        for (var round = 0; round < Rounds; round++)
        {
            object?[][] rows = [.. Enumerable.Range(0, 20).Select(i => new object?[] { customer.Title, $"T{round}-{i}", "100", "15.01.2027" })];
            var import = owner.ImportAsync("quotes", ImportCalls.Quotes(rows));
            var byHand = Task.WhenAll(Enumerable.Range(0, 5).Select(i => sales.NewQuoteAsync(customer.Id, $"El {round}-{i}", "100", api.Today().AddDays(30))));

            Assert.True((await import).Saved);
            await byHand;
        }

        var numbers = (await owner.PipelineAsync()).Items.Select(q => q.Number).ToList();
        Assert.Equal(before + (Rounds * 25), numbers.Count);
        Assert.Equal(numbers.Count, numbers.Distinct().Count());
        // None is missing either: what is taken is used.
        Assert.Equal(Enumerable.Range(1, numbers.Count).Select(n => $"TKF-2026-{n:000}").Order(StringComparer.Ordinal), numbers.Order(StringComparer.Ordinal));
    }
}
