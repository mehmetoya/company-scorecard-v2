using Scorecard.Domain.Common;

namespace Scorecard.Domain.Organizations;

/// <summary>
/// A tenant: the customer company. Its id is the tenant id of everything it owns; it is itself
/// tenant-owned (TenantId == Id), so one tenant can never read another's organization record.
/// </summary>
public sealed class Organization : ITenantOwned
{
    private Organization()
    {
        Name = string.Empty;
        CurrencyCode = "TRY";
        TimeZoneId = "Europe/Istanbul";
    }

    public Organization(Guid id, string name, string currencyCode, int fiscalYearStartMonth, string timeZoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(currencyCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        ArgumentOutOfRangeException.ThrowIfLessThan(fiscalYearStartMonth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fiscalYearStartMonth, 12);
        Id = id;
        TenantId = id;
        Name = name;
        CurrencyCode = currencyCode;
        FiscalYearStartMonth = fiscalYearStartMonth;
        TimeZoneId = timeZoneId;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; }

    public string CurrencyCode { get; private set; }

    public int FiscalYearStartMonth { get; private set; }

    public string TimeZoneId { get; private set; }

    public TimeZoneInfo TimeZone => TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
}
