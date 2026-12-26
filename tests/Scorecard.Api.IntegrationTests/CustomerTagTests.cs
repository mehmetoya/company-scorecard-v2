using System.Net;
using System.Net.Http.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0012 AC-9 (R-10): tags on the customer card.</summary>
[Trait("Category", "Integration")]
public sealed class CustomerTagTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tags_AreAddedChangedAndRemoved()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        string[] tags = [" sanayi ", "SANAYİ", "bayi"];
        var created = await sales.PostAsJsonAsync("/api/customers", new { title = "Ilgaz Mobilya", tags }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var customer = await FindAsync(sales, "Ilgaz Mobilya");
        Assert.Equal(["sanayi", "bayi"], customer.Tags);

        await PutAsync(sales, customer, ["ihracat"]);
        Assert.Equal(["ihracat"], (await FindAsync(sales, "Ilgaz Mobilya")).Tags);

        // A client that does not know tags changes the card without losing them (plan 0012, R-12).
        (await sales.PutCustomerAsync(customer.Id, "Ilgaz Mobilya", phone: "0312 555 01 01")).EnsureSuccessStatusCode();
        Assert.Equal(["ihracat"], (await FindAsync(sales, "Ilgaz Mobilya")).Tags);

        await PutAsync(sales, customer, []);
        Assert.Empty((await FindAsync(sales, "Ilgaz Mobilya")).Tags);
    }

    [Fact]
    public async Task BrokenTags_AreRefused_WithTheReason()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);

        Assert.Equal(["Bir etiket en çok 30 karakter olabilir."], await ErrorsAsync(sales, [new string('a', 31)]));
        Assert.Equal(["En çok 10 etiket eklenebilir."], await ErrorsAsync(sales, [.. Enumerable.Range(1, 11).Select(i => $"e{i}")]));
        Assert.Equal(["Etikette virgül olamaz."], await ErrorsAsync(sales, ["a,b"]));
        Assert.Equal(["Etiketler geçersiz bir karakter içeriyor."], await ErrorsAsync(sales, ["a\u0000b"]));
        Assert.DoesNotContain(await sales.CustomersAsync(), c => c.Title == "Etiketli");
    }

    private static async Task<string[]> ErrorsAsync(HttpClient client, string[] tags)
    {
        var response = await client.PostAsJsonAsync("/api/customers", new { title = "Etiketli", tags }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.FieldErrorsAsync())["tags"];
    }

    private static async Task PutAsync(HttpClient client, CustomerDto customer, string[] tags) =>
        (await client.PutAsJsonAsync($"/api/customers/{customer.Id}", new { title = customer.Title, tags }, Ct)).EnsureSuccessStatusCode();

    private static async Task<CustomerDto> FindAsync(HttpClient client, string title) => (await client.CustomersAsync()).Single(c => c.Title == title);
}
