using FluentValidation;
using Scorecard.Application.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Customers;

/// <summary>Spec 0003 R-6/R-7: the card's field rules and who sees which quotes in the counts.</summary>
internal static class CustomerRules
{
    public static readonly AppError TitleTaken = new(ErrorKind.Conflict, "customer_title_taken", "Bu unvanla bir müşteri zaten var.");

    public static readonly AppError NotFound = new(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı.");

    /// <summary>Sales counts only its own quotes; everyone else every quote.</summary>
    public static Guid? QuotesOf(ITenantContext caller) => caller.Role == Role.Sales ? caller.UserId : null;

    public static void Card<T>(AbstractValidator<T> validator, Func<T, string?> title, Func<T, string?> contactName, Func<T, string?> email, Func<T, string?> phone, Func<T, IReadOnlyList<string?>?> tags)
    {
        validator.RuleFor(c => title(c)).Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Unvan girin.").OverridePropertyName("title");
        validator.RuleFor(c => title(c)).Must(t => (t ?? string.Empty).Trim().Length <= Customer.TitleMaxLength).WithMessage("Unvan en çok 200 karakter olabilir.").OverridePropertyName("title");
        validator.RuleFor(c => contactName(c)).MaximumLength(Customer.ContactMaxLength).WithMessage("İletişim kişisi en çok 200 karakter olabilir.").OverridePropertyName("contactName");
        validator.RuleFor(c => email(c)).MaximumLength(Customer.ContactMaxLength).WithMessage("E-posta en çok 200 karakter olabilir.").OverridePropertyName("email");
        validator.RuleFor(c => email(c)).EmailAddress().When(c => !string.IsNullOrWhiteSpace(email(c))).WithMessage("Geçerli bir e-posta girin.").OverridePropertyName("email");
        validator.RuleFor(c => phone(c)).MaximumLength(Customer.ContactMaxLength).WithMessage("Telefon en çok 200 karakter olabilir.").OverridePropertyName("phone");
        TypedText.OneLine(validator, title, "title", "Unvan");
        TypedText.OneLine(validator, contactName, "contactName", "İletişim kişisi");
        TypedText.OneLine(validator, email, "email", "E-posta");
        TypedText.OneLine(validator, phone, "phone", "Telefon");
        validator.RuleFor(c => tags(c)).Custom((given, context) =>
        {
            if (CustomerTags.Normalize(given).Error is { } error)
            {
                context.AddFailure("tags", error.Message);
            }
            else if (given?.Any(t => t is not null && !InputText.IsPrintable(t.Trim())) == true)
            {
                context.AddFailure("tags", "Etiketler geçersiz bir karakter içeriyor.");
            }
        });
    }
}
