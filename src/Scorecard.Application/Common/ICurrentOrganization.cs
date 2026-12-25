using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Common;

/// <summary>The caller's own organization, found through the tenant filter only; null if none.</summary>
public interface ICurrentOrganization
{
    Task<Organization?> GetAsync(CancellationToken cancellationToken);
}

/// <summary>"Now" as the organization sees it: the instant, its calendar day and year in the organization's time zone.</summary>
public sealed record OrganizationNow(DateTimeOffset Instant, DateOnly Today, TimeZoneInfo TimeZone)
{
    public Period Month => new(Today.Year, Today.Month);

    public static OrganizationNow Of(TimeProvider clock, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var instant = clock.GetUtcNow();
        return new OrganizationNow(instant, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, timeZone).DateTime), timeZone);
    }
}

public static class CurrentOrganizationExtensions
{
    /// <summary>Today and the year in the organization's time zone (never the server's; Known trap); null without an organization.</summary>
    public static async Task<OrganizationNow?> NowAsync(this ICurrentOrganization organization, TimeProvider clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var found = await organization.GetAsync(cancellationToken).ConfigureAwait(false);
        return found is null ? null : OrganizationNow.Of(clock, found.TimeZone);
    }
}
