using FluentValidation;

namespace Scorecard.Application.Common;

/// <summary>
/// B-32: the one rule every free-text field has besides its own: no control character. PostgreSQL
/// refuses U+0000, so without it the request ends in a 500. A new text field gets one of these.
/// </summary>
internal static class TypedText
{
    /// <summary>A name, a title, a search: one line.</summary>
    public static void OneLine<T>(AbstractValidator<T> validator, Func<T, string?> text, string field, string label) =>
        Rule(validator, text, field, label, t => t);

    /// <summary>A note or a description: its lines and tabs stay.</summary>
    public static void Lines<T>(AbstractValidator<T> validator, Func<T, string?> text, string field, string label) =>
        Rule(validator, text, field, label, t => t.Replace("\r", null, StringComparison.Ordinal).Replace("\n", null, StringComparison.Ordinal).Replace("\t", null, StringComparison.Ordinal));

    private static void Rule<T>(AbstractValidator<T> validator, Func<T, string?> text, string field, string label, Func<string, string> without) =>
        validator.RuleFor(c => text(c))
            .Must(t => t is null || InputText.IsPrintable(without(t.Trim())))
            .WithMessage($"{label} geçersiz bir karakter içeriyor.")
            .OverridePropertyName(field);
}
