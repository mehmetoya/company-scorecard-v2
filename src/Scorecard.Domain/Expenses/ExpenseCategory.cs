using Scorecard.Domain.Common;

namespace Scorecard.Domain.Expenses;

/// <summary>
/// An organization's own expense category (spec 0008, R-3). Its name is unique within the organization
/// by Turkish folding (<see cref="NameKey"/>); categories are never renamed or deleted. The starting
/// list comes from the database, with the organization itself (plan 0008, R-1).
/// </summary>
public sealed class ExpenseCategory : ITenantOwned
{
    public const int NameMaxLength = 60;

    private ExpenseCategory()
    {
        Name = string.Empty;
        NameKey = string.Empty;
    }

    private ExpenseCategory(Guid id, Guid tenantId, string name)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        NameKey = KeyOf(name);
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; }

    /// <summary>The name trimmed and folded by Turkish rules: the uniqueness key.</summary>
    public string NameKey { get; private set; }

    /// <summary>The place in the starting list; null for a category the organization added.</summary>
    public int? DefaultOrder { get; private set; }

    public static string KeyOf(string? name) => TurkishText.Fold(name);

    public static (ExpenseCategory? Category, DomainError? Error) Create(Guid id, Guid tenantId, string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        return trimmed.Length switch
        {
            0 => (null, new DomainError("name_required", "Kategori adı girin.", "name")),
            > NameMaxLength => (null, new DomainError("name_too_long", "Kategori adı en çok 60 karakter olabilir.", "name")),
            _ => (new ExpenseCategory(id, tenantId, trimmed), null),
        };
    }
}
