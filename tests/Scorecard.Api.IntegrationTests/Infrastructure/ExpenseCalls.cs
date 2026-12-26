using System.Net.Http.Json;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

internal sealed record CategoryDto(Guid Id, string Name);

internal sealed record ExpenseDto(
    Guid Id, DateOnly Date, Guid CategoryId, string CategoryName, string Amount, string? Description, string Recurrence, string? LastMonth, uint Version);

internal sealed record ExpenseRowDto(
    Guid Id, DateOnly OccursOn, DateOnly Date, Guid CategoryId, string CategoryName, string Amount, string? Description, string Recurrence, string? LastMonth, uint Version);

internal sealed record ExpenseListDto(string Month, string MonthTotal, string ListTotal, IReadOnlyList<ExpenseRowDto> Items, string? FirstMonth, string? LastMonth);

internal sealed record ExpenseShareDto(string Category, string Amount);

internal sealed record ScorecardExpensesDto(string Month, string MonthIncome, string MonthExpense, string MonthNet, IReadOnlyList<ExpenseShareDto> ExpenseBreakdown);

internal sealed record ProjectionMonthDto(string Period, string Income, string Expense, string OneTimeExpense, string Net, string CumulativeNet);

internal sealed record ProjectionBeyondDto(string Amount, string? FirstMonth, string? LastMonth);

internal sealed record ProjectionDto(
    IReadOnlyList<ProjectionMonthDto> Months, string TotalIncome, string TotalExpense, string TotalNet, ProjectionBeyondDto Beyond, string Overdue, int OverdueCount);

/// <summary>What the expense form sends; monthly when <see cref="Recurrence"/> says so.</summary>
internal sealed record ExpenseForm(DateOnly? Date, Guid? CategoryId, string? Amount, string? Description = null, string? Recurrence = "None", string? LastMonth = null);

/// <summary>Expense API calls for the spec 0008 suites.</summary>
internal static class ExpenseCalls
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<IReadOnlyList<CategoryDto>> CategoriesAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<List<CategoryDto>>("/api/expense-categories", QuoteCalls.Json, Ct))!;

    public static async Task<Guid> CategoryIdAsync(this HttpClient client, string name) => (await client.CategoriesAsync()).Single(c => c.Name == name).Id;

    public static Task<HttpResponseMessage> PostCategoryAsync(this HttpClient client, string? name) =>
        client.PostAsJsonAsync("/api/expense-categories", new { name }, Ct);

    public static Task<HttpResponseMessage> PostExpenseAsync(this HttpClient client, ExpenseForm form) =>
        client.PostAsJsonAsync("/api/expenses", form, Ct);

    public static Task<HttpResponseMessage> PutExpenseAsync(this HttpClient client, Guid id, uint? version, ExpenseForm form) =>
        client.PutAsJsonAsync($"/api/expenses/{id}", new { version, form.Date, form.CategoryId, form.Amount, form.Description, form.Recurrence, form.LastMonth }, QuoteCalls.Json, Ct);

    public static Task<HttpResponseMessage> DeleteExpenseAsync(this HttpClient client, Guid id, uint? version) =>
        client.PostAsJsonAsync($"/api/expenses/{id}/delete", new { version }, Ct);

    public static async Task<ExpenseDto> ExpenseAsync(this HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<ExpenseDto>($"/api/expenses/{id}", QuoteCalls.Json, Ct))!;

    public static async Task<ExpenseListDto> ExpensesAsync(this HttpClient client, string month, Guid? categoryId = null) =>
        (await client.GetFromJsonAsync<ExpenseListDto>($"/api/expenses?month={month}" + (categoryId is null ? "" : $"&categoryId={categoryId}"), QuoteCalls.Json, Ct))!;

    public static async Task<ExpenseDto> NewExpenseAsync(this HttpClient client, string date, string category, string amount, string? description = null) =>
        await (await client.PostExpenseAsync(new ExpenseForm(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), await client.CategoryIdAsync(category), amount, description))).ReadExpenseAsync();

    public static async Task<ExpenseDto> NewMonthlyAsync(this HttpClient client, string date, string category, string amount, string? lastMonth = null, string? description = null) =>
        await (await client.PostExpenseAsync(new ExpenseForm(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), await client.CategoryIdAsync(category), amount, description, "Monthly", lastMonth))).ReadExpenseAsync();

    public static async Task<ScorecardExpensesDto> ScorecardExpensesAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<ScorecardExpensesDto>("/api/scorecard", QuoteCalls.Json, Ct))!;

    public static async Task<ProjectionDto> ProjectionAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<ProjectionDto>("/api/scorecard/projection", QuoteCalls.Json, Ct))!;

    public static ExpenseForm Form(this ExpenseDto e) => new(e.Date, e.CategoryId, e.Amount, e.Description, e.Recurrence, e.LastMonth);

    public static async Task<ExpenseDto> ReadExpenseAsync(this HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<ExpenseDto>(QuoteCalls.Json, Ct))!;
    }
}
