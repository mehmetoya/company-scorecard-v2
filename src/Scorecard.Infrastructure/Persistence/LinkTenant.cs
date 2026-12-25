namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// The tenant of a request that came in through a customer's link instead of a sign-in (spec 0009,
/// ADR 0002). Scoped to the request. Only <see cref="PublicLinkLookup"/> sets it, once, from the row
/// the key belongs to; the setter is internal so neither the API nor the public module can choose one.
/// </summary>
public sealed class LinkTenant
{
    public Guid? TenantId { get; private set; }

    internal void Resolve(Guid tenantId)
    {
        if (TenantId is { } already && already != tenantId)
        {
            throw new InvalidOperationException("A request belongs to one tenant.");
        }

        TenantId = tenantId;
    }
}
