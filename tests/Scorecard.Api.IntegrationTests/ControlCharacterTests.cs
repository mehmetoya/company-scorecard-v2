using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>B-32: PostgreSQL refuses U+0000, so a control character in typed text is a field error, not a 500.</summary>
[Trait("Category", "Integration")]
public sealed class ControlCharacterTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Bad = "Kötü\0metin";

    [Theory]
    [InlineData("Kötü\0metin")]
    [InlineData("Kötü\u0007metin")]
    [InlineData("Kötü\nmetin")]
    [InlineData("Kötü\uFFFEmetin")]
    public async Task OneLineField_IsAFieldError(string text)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = (await owner.CustomersAsync())[0].Id;
        var valid = api.Today().AddDays(30);

        await AssertFieldAsync("title", await owner.PostCustomerAsync(text));
        await AssertFieldAsync("contactName", await owner.PostCustomerAsync("Yeni", contactName: text));
        await AssertFieldAsync("phone", await owner.PostCustomerAsync("Yeni", phone: text));
        await AssertFieldAsync("email", await owner.PostCustomerAsync("Yeni", email: $"{text}@ornek.test"));
        await AssertFieldAsync("title", await owner.PutCustomerAsync(customer, text));
        await AssertFieldAsync("title", await owner.PostQuoteAsync(customer, text, "1000", valid));
        await AssertFieldAsync("title", await owner.PostJobAsync(customer, text, "1000"));
        await AssertFieldAsync("name", await owner.PostCategoryAsync(text));
    }

    [Fact]
    public async Task LongText_IsAFieldError()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = (await owner.CustomersAsync())[0].Id;
        var valid = api.Today().AddDays(30);
        var draft = await owner.NewQuoteAsync(customer, "Teklif", "1000", valid);
        var job = await owner.NewJobAsync("1000");
        var expense = new ExpenseForm(new DateOnly(2026, 12, 1), await owner.CategoryIdAsync("Kira"), "1000", Bad);

        await AssertFieldAsync("scopeNote", await owner.PostQuoteAsync(customer, "Teklif", "1000", valid, Bad));
        await AssertFieldAsync("scopeNote", await owner.PutDraftAsync(draft, "1000", valid, scopeNote: Bad));
        await AssertFieldAsync("note", await owner.CollectAsync(job.Id, job.Version, job.Lines[0].Id, api.Today(), "1000", Bad));
        await AssertFieldAsync("description", await owner.PostExpenseAsync(expense));
    }

    [Fact]
    public async Task LongText_KeepsItsLinesAndTabs()
    {
        const string text = "İlk satır\r\nikinci\tsatır\nüçüncü";
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = (await owner.CustomersAsync())[0].Id;
        var job = await owner.NewJobAsync("1000");

        var quote = await owner.NewQuoteAsync(customer, "Teklif", "1000", api.Today().AddDays(30), text);
        var expense = await owner.NewExpenseAsync("2026-12-01", "Kira", "1000", text);
        var collected = await (await owner.CollectAsync(job.Id, job.Version, job.Lines[0].Id, api.Today(), "1000", text)).ReadCollectedAsync();

        Assert.Equal((text, text, text), (quote.Revisions[0].ScopeNote, expense.Description, collected.Lines[0].Note));
    }

    [Theory]
    [InlineData("/api/quotes?q=a%00b")]
    [InlineData("/api/jobs?q=a%00b")]
    public async Task Search_IsRefused(string path)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var response = await owner.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task AssertFieldAsync(string field, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([field], (await response.FieldErrorsAsync()).Keys);
    }
}
