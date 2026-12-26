using Scorecard.Domain.Common;

namespace Scorecard.Domain.Customers;

/// <summary>
/// A light customer card (spec 0003, R-6): a title, unique within the organization by Turkish
/// folding (<see cref="TitleKey"/>), optional contact details, and tags (spec 0012). Customers are never deleted.
/// </summary>
public sealed class Customer : ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int ContactMaxLength = 200;

    private Customer()
    {
        Title = string.Empty;
        TitleKey = string.Empty;
    }

    /// <param name="tags">Already normalized (<see cref="CustomerTags.Normalize"/>).</param>
    public Customer(Guid id, Guid tenantId, string title, string? contactName, string? email, string? phone, DateTimeOffset createdAt, IReadOnlyList<string>? tags = null)
    {
        Id = id;
        TenantId = tenantId;
        CreatedAt = createdAt;
        Title = string.Empty;
        TitleKey = string.Empty;
        Apply(title, contactName, email, phone);
        Tags = [.. tags ?? []];
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Title { get; private set; }

    /// <summary>The title folded by Turkish rules and trimmed: the uniqueness key and the search text.</summary>
    public string TitleKey { get; private set; }

    public string? ContactName { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>In the order they were given; at most <see cref="CustomerTags.MaxCount"/>.</summary>
    public IReadOnlyList<string> Tags { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public static string KeyOf(string title) => TurkishText.Fold(title);

    /// <param name="tags">Already normalized; null leaves the tags as they are (plan 0012, R-12).</param>
    public void Update(string title, string? contactName, string? email, string? phone, IReadOnlyList<string>? tags = null)
    {
        Apply(title, contactName, email, phone);
        if (tags is not null)
        {
            Tags = [.. tags];
        }
    }

    private void Apply(string title, string? contactName, string? email, string? phone)
    {
        var trimmed = (title ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Length > TitleMaxLength)
        {
            throw new ArgumentException("A customer title is 1–200 characters.", nameof(title));
        }

        Title = trimmed;
        TitleKey = KeyOf(trimmed);
        ContactName = Blank(contactName);
        Email = Blank(email);
        Phone = Blank(phone);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
