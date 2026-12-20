using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.Endpoints;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>
/// docs/testing.md, "Komşu kiracı paketi": every endpoint declares its tenancy; a tenant never sees
/// another tenant's data; an id route answers another tenant's id with 404, never 403.
/// </summary>
[Trait("Category", "Integration")]
public sealed class NeighborTenantTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private IReadOnlyList<RouteEndpoint> Endpoints() =>
        [.. api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

    [Fact]
    public void EveryEndpoint_DeclaresItsTenancy()
    {
        var undeclared = Endpoints().Where(e => e.Metadata.GetMetadata<TenancyMetadata>() is null).Select(e => e.RoutePattern.RawText).ToList();

        Assert.NotEmpty(Endpoints());
        Assert.Empty(undeclared);
    }

    [Fact]
    public async Task EveryEndpoint_DeniesByDefault()
    {
        // docs/security.md: default deny. The fallback policy covers an endpoint that forgets its own.
        var fallback = await api.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync();
        Assert.NotNull(fallback);
        Assert.Contains(fallback.Requirements, r => r is DenyAnonymousAuthorizationRequirement);

        var anonymousClient = api.CreateHttpsClient();
        foreach (var endpoint in Endpoints())
        {
            var path = endpoint.RoutePattern.RawText!;
            var tenancy = endpoint.Metadata.GetMetadata<TenancyMetadata>()!.Tenancy;
            if (tenancy == Tenancy.Anonymous)
            {
                Assert.StartsWith("/api/auth/", path, StringComparison.Ordinal);
                continue;
            }

            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
            if (methods.Contains("GET"))
            {
                var response = await anonymousClient.GetAsync(path.Replace("{id}", DevSeed.KuzeyId.ToString(), StringComparison.Ordinal), TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
    }

    [Fact]
    public async Task EveryEndpoint_IsClassifiedAndIsolated()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);

        foreach (var endpoint in Endpoints())
        {
            var tenancy = endpoint.Metadata.GetMetadata<TenancyMetadata>()!.Tenancy;
            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
            var path = endpoint.RoutePattern.RawText!;
            if (tenancy == Tenancy.TenantImplicit && methods.Contains("GET"))
            {
                // Forged tenant hints are ignored: the token alone decides.
                var asBoreas = await boreas.GetStringAsync($"{path}?tenantId={DevSeed.KuzeyId}&tid={DevSeed.KuzeyId}", TestContext.Current.CancellationToken);
                var asKuzey = await kuzey.GetStringAsync(path, TestContext.Current.CancellationToken);
                Assert.DoesNotContain(Seed.KuzeyName, asBoreas, StringComparison.Ordinal);
                Assert.DoesNotContain(Seed.BoreasName, asKuzey, StringComparison.Ordinal);
            }
            else if (tenancy == Tenancy.TenantIdRoute)
            {
                // Spec 0001 has no id routes; the first one is checked here with Kuzey's id → 404.
                var route = path.Replace("{id}", DevSeed.KuzeyId.ToString(), StringComparison.Ordinal);
                var response = await boreas.GetAsync(route, TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }
        }
    }
}
