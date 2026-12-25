using System.Net;
using System.Net.Http.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>
/// Spec 0003 AC-1: TKF-YYYY-NNN per organization and year, in the organization's time zone, never
/// shared. The demo seed already holds 2026 quotes, so each test moves the clock into a year of its
/// own where the organization has none yet: the first quote of that year is -001.
/// </summary>
[Trait("Category", "Integration")]
public sealed class QuoteNumberingTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private int NextFreshYear() => api.Today().Year + 1;

    [Fact]
    public async Task FirstQuote_GetsTkf001_ThenTkf002()
    {
        var year = NextFreshYear();
        api.MoveTo(new DateTime(year, 3, 2, 10, 0, 0));
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var customer = await sales.NewCustomerAsync($"Numara Müşterisi {year}");

        var first = await sales.NewQuoteAsync(customer.Id, "Birinci", "1000", api.Today().AddDays(10));
        var second = await sales.NewQuoteAsync(customer.Id, "İkinci", "1000", api.Today().AddDays(10));

        Assert.Equal($"TKF-{year}-001", first.Number);
        Assert.Equal($"TKF-{year}-002", second.Number);
        Assert.Equal(("Draft", 0), (first.Status, Assert.Single(first.Revisions).Number));
        Assert.Equal(await sales.UserIdAsync(), first.ResponsibleUserId);
    }

    [Fact]
    public async Task OtherTenant_DoesNotShareSequence()
    {
        var year = NextFreshYear();
        api.MoveTo(new DateTime(year, 2, 1, 10, 0, 0));
        var kuzey = await api.SignedInClientAsync(Seed.KuzeySales);
        var boreas = await api.SignedInClientAsync(Seed.BoreasSales);
        var kuzeyCustomer = (await kuzey.CustomersAsync())[0];
        var boreasCustomer = (await boreas.CustomersAsync())[0];

        var k1 = await kuzey.NewQuoteAsync(kuzeyCustomer.Id, "K1", "1000", api.Today().AddDays(10));
        var k2 = await kuzey.NewQuoteAsync(kuzeyCustomer.Id, "K2", "1000", api.Today().AddDays(10));
        var b1 = await boreas.NewQuoteAsync(boreasCustomer.Id, "B1", "1000", api.Today().AddDays(10));

        Assert.Equal([$"TKF-{year}-001", $"TKF-{year}-002"], [k1.Number, k2.Number]);
        Assert.Equal($"TKF-{year}-001", b1.Number);
    }

    [Fact]
    public async Task YearBoundary_InTenantTimeZone()
    {
        var year = NextFreshYear();
        var validUntil = new DateOnly(year + 1, 6, 30);

        // 31 December 23:59 in Istanbul (20:59 UTC) is still the old year…
        api.MoveTo(new DateTime(year, 12, 31, 23, 59, 0));
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var customer = (await sales.CustomersAsync())[0];
        var lastOfYear = await sales.NewQuoteAsync(customer.Id, "Yıl sonu", "1000", validUntil);

        // …1 January 00:00 in Istanbul (21:00 UTC, still 31 December in UTC) is the new year's first.
        api.MoveTo(new DateTime(year + 1, 1, 1, 0, 0, 0));
        Assert.Equal(year, api.Clock.GetUtcNow().UtcDateTime.Year);
        sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var firstOfYear = await sales.NewQuoteAsync(customer.Id, "Yıl başı", "1000", validUntil);

        Assert.Equal($"TKF-{year}-001", lastOfYear.Number);
        Assert.Equal($"TKF-{year + 1}-001", firstOfYear.Number);
    }

    [Fact]
    public async Task ParallelCreates_GetDistinctNumbers()
    {
        var year = NextFreshYear();
        api.MoveTo(new DateTime(year, 5, 4, 10, 0, 0));
        var clients = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => api.SignedInClientAsync(Seed.BoreasOwner)));
        var customer = (await clients[0].CustomersAsync())[0];

        // The very first number of a year (sequence row created on the fly) is the hardest race.
        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(i =>
            clients[i % clients.Length].PostQuoteAsync(customer.Id, $"Paralel {i}", "1000", api.Today().AddDays(10))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var numbers = new List<string>();
        foreach (var response in responses)
        {
            numbers.Add((await response.Content.ReadFromJsonAsync<QuoteDto>(QuoteCalls.Json, TestContext.Current.CancellationToken))!.Number);
        }

        Assert.Equal(Enumerable.Range(1, 12).Select(n => $"TKF-{year}-{n:D3}"), numbers.Order(StringComparer.Ordinal));
    }
}
