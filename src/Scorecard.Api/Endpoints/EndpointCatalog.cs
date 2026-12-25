namespace Scorecard.Api.Endpoints;

/// <summary>
/// How an endpoint relates to tenants. Every endpoint declares one; the neighbor-tenant suite fails
/// for an undeclared endpoint and calls every <see cref="TenantIdRoute"/> with another tenant's id.
/// </summary>
public enum Tenancy
{
    /// <summary>No tenant data (login, refresh, logout).</summary>
    Anonymous = 1,

    /// <summary>Tenant data, tenant taken from the token only; no id in the route.</summary>
    TenantImplicit = 2,

    /// <summary>Tenant data addressed by an id in the route: another tenant's id must answer 404.</summary>
    TenantIdRoute = 3,

    /// <summary>One quote of one tenant, opened by a customer link's key instead of a sign-in (spec 0009).</summary>
    PublicLink = 4,
}

public sealed record TenancyMetadata(Tenancy Tenancy);

public static class EndpointCatalog
{
    public static TBuilder WithTenancy<TBuilder>(this TBuilder builder, Tenancy tenancy)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new TenancyMetadata(tenancy));
        return builder;
    }
}
