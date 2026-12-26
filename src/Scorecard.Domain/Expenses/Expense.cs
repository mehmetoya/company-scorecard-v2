using Scorecard.Domain.Common;

namespace Scorecard.Domain.Expenses;

/// <summary>What the user enters for an expense, on adding and on editing it.</summary>
public sealed record ExpenseTerms(DateOnly Date, Guid CategoryId, Money Amount, string? Description, ExpenseRecurrence Recurrence, Period? LastMonth);

/// <summary>
/// An expense, one-time or monthly (spec 0008, R-1/R-2). A monthly expense is one record: the months it
/// counts in are computed, never stored (BR-8), so an edit changes the whole series.
/// </summary>
public sealed class Expense : ITenantOwned
{
    public const int DescriptionMaxLength = 500;
    public const int FirstYear = 2000;
    public const int LastYear = 2099;

    private Expense()
    {
    }

    private Expense(Guid id, Guid tenantId, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>The day of a one-time expense; the first day a monthly one counts.</summary>
    public DateOnly Date { get; private set; }

    public Guid CategoryId { get; private set; }

    public Money Amount { get; private set; }

    public string? Description { get; private set; }

    public ExpenseRecurrence Recurrence { get; private set; }

    /// <summary>The last month a monthly expense counts in; null while it runs on.</summary>
    public Period? LastMonth { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The import row the expense came from (spec 0012, R-4); null for one entered by hand.</summary>
    public string? ImportKey { get; private set; }

    /// <summary>The row version the database keeps (PostgreSQL xmin); a stale one is refused (R-6).</summary>
    public uint Version { get; private set; }

    public bool IsMonthly => Recurrence == ExpenseRecurrence.Monthly;

    public Period FirstMonth => new(Date.Year, Date.Month);

    /// <summary>The first broken rule of the terms, or null.</summary>
    public static DomainError? Check(ExpenseTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (terms.Date.Year is < FirstYear or > LastYear)
        {
            return new DomainError("date_out_of_range", "Tarih 2000 ile 2099 arasında olmalı.", "date");
        }

        if (terms.CategoryId == Guid.Empty)
        {
            return new DomainError("category_required", "Kategori seçin.", "categoryId");
        }

        if (terms.Amount <= Money.Zero)
        {
            return new DomainError("amount_not_positive", "Tutar 0'dan büyük olmalı.", "amount");
        }

        if ((terms.Description ?? string.Empty).Trim().Length > DescriptionMaxLength)
        {
            return new DomainError("description_too_long", "Açıklama en çok 500 karakter olabilir.", "description");
        }

        return terms.LastMonth is { } last ? CheckLastMonth(terms, last) : null;
    }

    public static (Expense? Expense, DomainError? Error) Create(Guid id, Guid tenantId, ExpenseTerms terms, DateTimeOffset now, string? importKey = null)
    {
        var expense = new Expense(id, tenantId, now) { ImportKey = importKey };
        var error = expense.Edit(terms, now);
        return error is null ? (expense, null) : (null, error);
    }

    /// <summary>R-2: replaces every value; for a monthly expense this changes all of its months, past ones too.</summary>
    public DomainError? Edit(ExpenseTerms terms, DateTimeOffset now)
    {
        var error = Check(terms);
        if (error is not null)
        {
            return error;
        }

        Date = terms.Date;
        CategoryId = terms.CategoryId;
        Amount = terms.Amount;
        Description = string.IsNullOrWhiteSpace(terms.Description) ? null : terms.Description.Trim();
        Recurrence = terms.Recurrence;
        LastMonth = terms.LastMonth;
        UpdatedAt = now;
        return null;
    }

    /// <summary>
    /// The day the expense counts on in a month, or null when it does not count there. A series that
    /// starts on the 31st counts on the last day of a shorter month.
    /// </summary>
    public DateOnly? OccursOn(Period month)
    {
        var counts = IsMonthly
            ? month >= FirstMonth && (LastMonth is null || month <= LastMonth)
            : month == FirstMonth;
        return counts ? new DateOnly(month.Year, month.Month, Math.Min(Date.Day, DateTime.DaysInMonth(month.Year, month.Month))) : null;
    }

    private static DomainError? CheckLastMonth(ExpenseTerms terms, Period last)
    {
        if (terms.Recurrence != ExpenseRecurrence.Monthly)
        {
            return new DomainError("last_month_not_monthly", "Son ay yalnız aylık giderde seçilir.", "lastMonth");
        }

        if (last < new Period(terms.Date.Year, terms.Date.Month))
        {
            return new DomainError("last_month_before_first", "Son ay başlangıç ayından önce olamaz.", "lastMonth");
        }

        return last.Year > LastYear ? new DomainError("last_month_out_of_range", "Son ay en geç 2099 yılında olabilir.", "lastMonth") : null;
    }
}
