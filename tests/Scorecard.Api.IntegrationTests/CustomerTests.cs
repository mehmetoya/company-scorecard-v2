using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0003 AC-6: the customer card, unique titles per organization by Turkish rules.</summary>
[Trait("Category", "Integration")]
public sealed class CustomerTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Create_RequiresTitle()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var blank = await owner.PostCustomerAsync("   ");
        var tooLong = await owner.PostCustomerAsync(new string('u', 201));

        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(["Unvan girin."], (await blank.FieldErrorsAsync())["title"]);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Contains("title", (await tooLong.FieldErrorsAsync()).Keys);
    }

    [Fact]
    public async Task DuplicateTitle_CaseAndSpaceInsensitive()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = await owner.CustomersAsync();
        Assert.Contains(before, c => c.Title == "Vega Lojistik");

        var vega = await owner.PostCustomerAsync(" vega lojistik ");
        await owner.NewCustomerAsync("IŞIK Yapı");
        var isik = await owner.PostCustomerAsync("ışık yapı");

        Assert.Equal(HttpStatusCode.Conflict, vega.StatusCode);
        Assert.Equal("customer_title_taken", await vega.CodeAsync());
        Assert.Equal(HttpStatusCode.Conflict, isik.StatusCode);
        Assert.Equal(before.Count + 1, (await owner.CustomersAsync()).Count);
    }

    [Fact]
    public async Task SameTitle_OtherTenant_Allowed()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        await boreas.NewCustomerAsync("Liman İşletmesi");

        var created = await kuzey.PostCustomerAsync("Liman İşletmesi");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Single(await kuzey.CustomersAsync(), c => c.Title == "Liman İşletmesi");
        Assert.Single(await boreas.CustomersAsync(), c => c.Title == "Liman İşletmesi");
    }

    [Fact]
    public async Task Edit_Works()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var customer = await sales.NewCustomerAsync("Meltem Kimya");

        var edited = await sales.PutCustomerAsync(customer.Id, "Meltem Kimya A.Ş.", "Can Er", "can@meltem.example", "0216 000 00 00");
        var clash = await sales.PutCustomerAsync(customer.Id, "VEGA LOJİSTİK");
        var invalidEmail = await sales.PutCustomerAsync(customer.Id, "Meltem Kimya A.Ş.", email: "e-posta-değil");

        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var listed = Assert.Single(await sales.CustomersAsync(), c => c.Id == customer.Id);
        Assert.Equal(("Meltem Kimya A.Ş.", "Can Er", "can@meltem.example", "0216 000 00 00"), (listed.Title, listed.ContactName, listed.Email, listed.Phone));
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidEmail.StatusCode);
        Assert.Equal("Meltem Kimya A.Ş.", Assert.Single(await sales.CustomersAsync(), c => c.Id == customer.Id).Title);
    }

    [Fact]
    public async Task Edit_OtherTenantCustomer_IsNotFound()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var kuzeyCustomer = (await kuzey.CustomersAsync())[0];

        var response = await boreas.PutCustomerAsync(kuzeyCustomer.Id, "Ele geçirildi");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(kuzeyCustomer.Title, Assert.Single(await kuzey.CustomersAsync(), c => c.Id == kuzeyCustomer.Id).Title);
        Assert.DoesNotContain(await boreas.CustomersAsync(), c => c.Id == kuzeyCustomer.Id);
    }
}
