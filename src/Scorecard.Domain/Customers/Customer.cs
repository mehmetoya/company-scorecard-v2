using Scorecard.Domain.Common;

namespace Scorecard.Domain.Customers;

/// <summary>
/// A light customer card (spec 0003, R-6): a title, unique within the organization by Turkish
/// folding (<see cref="TitleKey"/>), and optional contact details. Customers are never deleted.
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

    public Customer(Guid id, Guid tenantId, string title, string? contactName, string? email, string? phone, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        CreatedAt = createdAt;
        Title = string.Empty;
        TitleKey = string.Empty;
        Apply(title, contactName, email, phone);
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Title { get; private set; }

    /// <summary>The title folded by Turkish rules and trimmed: the uniqueness key and the search text.</summary>
    public string TitleKey { get; private set; }

    public string? ContactName { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static string KeyOf(string title) => TurkishText.Fold(title);

    public void Update(string title, string? contactName, string? email, string? phone) => Apply(title, contactName, email, phone);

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
