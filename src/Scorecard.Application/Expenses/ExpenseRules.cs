using System.Globalization;
using FluentValidation;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;

namespace Scorecard.Application.Expenses;

/// <summary>What the expense form sends: the amount as text, the last month as "YYYY-MM".</summary>
public sealed record ExpenseInput(DateOnly? Date, Guid? CategoryId, string? Amount, string? Description, ExpenseRecurrence? Recurrence, string? LastMonth);

/// <summary>The rules, errors and event texts the expense messages share.</summary>
internal static class ExpenseRules
{
    public static readonly AppError NotFound = new(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı.");

    public static readonly AppError Changed = new(ErrorKind.Conflict, "expense_changed", "Gider bu arada değişti; sayfayı yenileyip tekrar deneyin.");

    public static AppError CategoryExists(string name) => new(ErrorKind.Conflict, "category_exists", $"Bu adla bir kategori zaten var: {name}.");

    public static AppError Invalid(DomainError error) =>
        new(ErrorKind.Validation, "validation", "Girilen bilgiler geçersiz.", new Dictionary<string, string[]>(StringComparer.Ordinal) { [error.Field ?? string.Empty] = [error.Message] });

    public static void Version<T>(AbstractValidator<T> validator, Func<T, uint?> version) =>
        validator.RuleFor(c => version(c)).NotNull().WithMessage("Gider sürümü eksik; sayfayı yenileyin.").OverridePropertyName("version");

    /// <summary>Every field that is wrong by itself; <see cref="Expense.Check"/> then looks at them together.</summary>
    public static void Fields<T>(AbstractValidator<T> validator, Func<T, ExpenseInput> input)
    {
        validator.RuleFor(c => input(c).Date).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Tarih girin.")
            .Must(d => d!.Value.Year is >= Expense.FirstYear and <= Expense.LastYear).WithMessage("Tarih 2000 ile 2099 arasında olmalı.")
            .OverridePropertyName("date");
        validator.RuleFor(c => input(c).CategoryId).Must(id => id is not null && id != Guid.Empty).WithMessage("Kategori seçin.").OverridePropertyName("categoryId");
        validator.RuleFor(c => input(c).Amount).Custom((amount, context) =>
        {
            if (AmountInput.Check(amount) is { } message)
            {
                context.AddFailure("amount", message);
            }
        });
        validator.RuleFor(c => input(c).Description).Must(d => (d ?? string.Empty).Trim().Length <= Expense.DescriptionMaxLength)
            .WithMessage("Açıklama en çok 500 karakter olabilir.").OverridePropertyName("description");
        TypedText.Lines(validator, c => input(c).Description, "description", "Açıklama");
        validator.RuleFor(c => input(c).Recurrence).Must(r => r is { } value && Enum.IsDefined(value)).WithMessage("Tekrar seçin.").OverridePropertyName("recurrence");
        validator.RuleFor(c => input(c).LastMonth).Must(m => string.IsNullOrEmpty(m) || Period.TryParse(m, out _)).WithMessage("Son ay geçersiz.").OverridePropertyName("lastMonth");
    }

    /// <summary>The terms of an input that passed <see cref="Fields"/>.</summary>
    public static ExpenseTerms Terms(ExpenseInput input) => new(
        input.Date!.Value,
        input.CategoryId!.Value,
        new Money(AmountInput.Parse(input.Amount)!.Value),
        input.Description,
        input.Recurrence!.Value,
        Period.TryParse(input.LastMonth, out var last) ? last : null);

    public static EventLogEntry Event(Guid tenantId, Guid entityId, string entityType, string type, string? before, string? after, Guid actor, DateTimeOffset now) =>
        new(Guid.CreateVersion7(now), tenantId, entityType, entityId, type, before, after, actor, now);

    /// <summary>An expense as the event log records it: "2026-12-01 Kira 18000.00 monthly until 2027-06: Ofis kirası".</summary>
    public static string Describe(Expense expense, string categoryName)
    {
        var recurrence = expense.IsMonthly ? "monthly" : "once";
        var until = expense.LastMonth is { } last ? $" until {last}" : string.Empty;
        var note = expense.Description is null ? string.Empty : $": {expense.Description}";
        return string.Create(CultureInfo.InvariantCulture, $"{expense.Date:yyyy-MM-dd} {categoryName} {expense.Amount} {recurrence}{until}{note}");
    }
}
