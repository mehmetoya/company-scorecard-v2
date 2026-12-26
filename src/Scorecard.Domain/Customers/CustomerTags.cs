using Scorecard.Domain.Common;

namespace Scorecard.Domain.Customers;

/// <summary>
/// The labels on a customer card (spec 0012, R-10): at most ten, each up to 30 characters; two that differ
/// only in Turkish upper and lower case are one, and the first spelling stays.
/// </summary>
public static class CustomerTags
{
    public const int MaxCount = 10;
    public const int MaxLength = 30;

    /// <summary>Trimmed, without blanks and repeats, in the order given; or the broken rule.</summary>
    public static (IReadOnlyList<string> Tags, DomainError? Error) Normalize(IEnumerable<string?>? tags)
    {
        var clean = new List<string>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tag in tags ?? [])
        {
            var text = (tag ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                continue;
            }

            if (text.Length > MaxLength)
            {
                return ([], new DomainError("tag_too_long", "Bir etiket en çok 30 karakter olabilir.", "tags"));
            }

            // The comma separates tags in the form and in the import template.
            if (text.Contains(',', StringComparison.Ordinal))
            {
                return ([], new DomainError("tag_has_comma", "Etikette virgül olamaz.", "tags"));
            }

            if (keys.Add(TurkishText.Fold(text)))
            {
                clean.Add(text);
            }

            if (clean.Count > MaxCount)
            {
                return ([], new DomainError("too_many_tags", "En çok 10 etiket eklenebilir.", "tags"));
            }
        }

        return (clean, null);
    }
}
