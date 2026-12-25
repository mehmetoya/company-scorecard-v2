using System.Net;
using System.Net.Http.Json;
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

            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
            if (tenancy == Tenancy.PublicLink)
            {
                // The one exception docs/security.md names: /public/*, opened by a link's key (spec 0009).
                // Without a key every method is refused with the answer an unknown key gets.
                Assert.StartsWith("/public/", path, StringComparison.Ordinal);
                Assert.NotEmpty(methods);
                foreach (var method in methods)
                {
                    using var request = new HttpRequestMessage(new HttpMethod(method), path);
                    if (method != "GET")
                    {
                        request.Content = JsonContent.Create(new { revision = 0, name = "Komşu" });
                    }

                    var refused = await anonymousClient.SendAsync(request, TestContext.Current.CancellationToken);
                    Assert.Equal((HttpStatusCode.NotFound, "link_invalid"), (refused.StatusCode, await refused.CodeAsync()));
                }

                continue;
            }

            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            if (methods.Contains("GET"))
            {
                var response = await anonymousClient.GetAsync(path.Replace("{id}", DevSeed.KuzeyId.ToString(), StringComparison.Ordinal), TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
    }

    [Fact]
    public async Task Search_FindsOnlyOwnTenantsRecords()
    {
        // Spec 0003 AC-8 (review round 1, L-1): the search path stays inside the tenant. First prove
        // the neighbor's record is really found by its own search (B-12 pattern), then that the same
        // words find nothing of it from the other tenant.
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        string[] searches = ["?q=meridyen", "?q=y%C4%B1ll%C4%B1k%20bak%C4%B1m", "?q=TKF-2026-001"];

        foreach (var search in searches)
        {
            var own = (await kuzey.PipelineAsync(search)).Items;
            Assert.Contains(own, q => q.Title == "Yıllık Bakım Sözleşmesi");
            var kuzeyIds = own.Select(q => q.Id).ToHashSet();

            var neighbor = (await boreas.PipelineAsync(search)).Items;
            Assert.DoesNotContain(neighbor, q => kuzeyIds.Contains(q.Id));
        }
    }

    [Fact]
    public async Task WinRateAndOpenPipeline_CountOnlyOwnTenant()
    {
        // Spec 0004 AC-6: Kuzey's own numbers move first (the records really exist), Boreas' do not.
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var kuzeyRate = (await kuzey.PipelineAsync()).WinRate;
        var kuzeyOpen = await kuzey.OpenPipelineAsync();
        var boreasRate = (await boreas.PipelineAsync()).WinRate;
        var boreasOpen = await boreas.OpenPipelineAsync();

        await kuzey.ClosedAsync(api, "Won");
        await kuzey.ClosedAsync(api, "Lost", "Price");
        await kuzey.SentAsync(api, "990000");

        var kuzeyAfter = (await kuzey.PipelineAsync()).WinRate;
        Assert.Equal((kuzeyRate.Won + 1, kuzeyRate.Lost + 1), (kuzeyAfter.Won, kuzeyAfter.Lost));
        Assert.Equal(kuzeyOpen.Count + 1, (await kuzey.OpenPipelineAsync()).Count);
        var boreasAfter = (await boreas.PipelineAsync()).WinRate;
        Assert.Equal((boreasRate.Won, boreasRate.Lost, boreasRate.Decided), (boreasAfter.Won, boreasAfter.Lost, boreasAfter.Decided));
        Assert.Equal(boreasRate.LossReasons, boreasAfter.LossReasons);
        Assert.Equal(boreasOpen, await boreas.OpenPipelineAsync());
    }

    [Fact]
    public async Task EveryEndpoint_IsClassifiedAndIsolated()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);

        // Spec 0003 (AC-8): an id route is called with a real record of the neighbor, with every
        // method it serves and a body that passes validation, so only the tenant check can stop it.
        var kuzeyCustomer = (await kuzey.CustomersAsync())[0];
        var kuzeyQuote = (await kuzey.PipelineAsync()).Items[0];
        var kuzeyJob = await kuzey.NewJobAsync("48000", new PlanDto("OpenEnded", "2026-12"));
        var kuzeyJobBefore = await kuzey.GetStringAsync($"/api/jobs/{kuzeyJob.Id}", TestContext.Current.CancellationToken);
        var kuzeyBefore = (await kuzey.GetStringAsync("/api/customers", TestContext.Current.CancellationToken), await kuzey.GetStringAsync($"/api/quotes/{kuzeyQuote.Id}", TestContext.Current.CancellationToken));
        // Spec 0008: an expense and a category of the neighbor's own.
        (await kuzey.PostCategoryAsync("Kuzeye Has")).EnsureSuccessStatusCode();
        var kuzeyExpense = await kuzey.NewMonthlyAsync("2026-01-01", "Kuzeye Has", "77123.45", null, "Kuzey gideri");
        // Spec 0010 (AC-7): a neighbor's user, and the neighbor's whole user list before and after.
        var kuzeyUser = await kuzey.UserAsync(Seed.KuzeySales);
        var kuzeyUsersBefore = await kuzey.GetStringAsync("/api/users", TestContext.Current.CancellationToken);
        var neighborIds = new Dictionary<string, Guid>(StringComparer.Ordinal)
        {
            ["/api/customers/"] = kuzeyCustomer.Id,
            ["/api/quotes/"] = kuzeyQuote.Id,
            ["/api/jobs/"] = kuzeyJob.Id,
            ["/api/expenses/"] = kuzeyExpense.Id,
            ["/api/users/"] = kuzeyUser.Id,
        };
        var body = new
        {
            version = kuzeyQuote.Version,
            customerId = (await boreas.CustomersAsync())[0].Id,
            title = "Komşu",
            amount = "1000",
            validUntil = new DateOnly(2027, 6, 30),
            scopeNote = (string?)null,
            outcome = "Abandoned",
            lossReason = (string?)null,
            userId = await boreas.UserIdAsync(),
            lines = new[] { new { period = "2026-12", amount = "48000" } },
            lastMonth = "2027-03",
            date = new DateOnly(2026, 12, 1),
            categoryId = await boreas.CategoryIdAsync("Kira"),
            recurrence = "Monthly",
            collectedOn = api.Today(),
            note = "Komşu",
            role = "Viewer",
        };
        var idRoutes = 0;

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
                Assert.DoesNotContain(kuzeyQuote.Id.ToString(), asBoreas, StringComparison.Ordinal);
                Assert.DoesNotContain(kuzeyCustomer.Id.ToString(), asBoreas, StringComparison.Ordinal);
                Assert.DoesNotContain(kuzeyJob.Id.ToString(), asBoreas, StringComparison.Ordinal);
                foreach (var trace in new[] { kuzeyExpense.Id.ToString(), kuzeyExpense.CategoryId.ToString(), "Kuzeye Has", "77123.45" })
                {
                    Assert.DoesNotContain(trace, asBoreas, StringComparison.Ordinal);
                }
                Assert.DoesNotContain(kuzeyUser.Id.ToString(), asBoreas, StringComparison.Ordinal);
            }
            else if (tenancy == Tenancy.TenantIdRoute)
            {
                var prefix = neighborIds.Keys.SingleOrDefault(p => path.StartsWith(p, StringComparison.Ordinal));
                Assert.True(prefix is not null, $"No neighbor record for the id route {path}: add one to this suite.");
                var route = path.Replace("{id}", neighborIds[prefix].ToString(), StringComparison.Ordinal)
                    .Replace("{lineId}", kuzeyJob.Lines[0].Id.ToString(), StringComparison.Ordinal);
                Assert.DoesNotContain("{", route, StringComparison.Ordinal);
                foreach (var method in methods)
                {
                    using var request = new HttpRequestMessage(new HttpMethod(method), route);
                    if (method != "GET")
                    {
                        request.Content = JsonContent.Create(body);
                    }

                    var response = await boreas.SendAsync(request, TestContext.Current.CancellationToken);
                    Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{method} {path} answered {(int)response.StatusCode} for another tenant's id");
                    idRoutes++;
                }
            }
        }

        // Nothing the calls above sent reached Kuzey's records.
        Assert.True(idRoutes > 0);
        Assert.Equal(kuzeyUsersBefore, await kuzey.GetStringAsync("/api/users", TestContext.Current.CancellationToken));
        Assert.Equal(kuzeyBefore, (await kuzey.GetStringAsync("/api/customers", TestContext.Current.CancellationToken), await kuzey.GetStringAsync($"/api/quotes/{kuzeyQuote.Id}", TestContext.Current.CancellationToken)));
        Assert.Equal(kuzeyExpense, await kuzey.ExpenseAsync(kuzeyExpense.Id));
        Assert.Equal(kuzeyJobBefore, await kuzey.GetStringAsync($"/api/jobs/{kuzeyJob.Id}", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Targets_StayInsideTheirTenant()
    {
        // Spec 0007 AC-6: both tenants keep their own target for the same month; the page, the
        // history and the scorecard of one never show or change the other's.
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        await (await kuzey.SaveTargetsAsync(null, TargetCalls.Months((12, "777000")), TargetCalls.Quarters((4, "888000")))).ReadTargetsAsync();
        var kuzeyBefore = await kuzey.GetStringAsync("/api/targets", TestContext.Current.CancellationToken);

        var empty = await boreas.TargetsAsync();
        Assert.Null(empty.Version);
        Assert.All(empty.Months, m => Assert.Null(m.Amount));
        Assert.Empty(empty.History);

        var saved = await (await boreas.SaveTargetsAsync(null, TargetCalls.Months((12, "111000")))).ReadTargetsAsync();

        Assert.Equal("111000.00", saved.Months[11].Amount);
        Assert.All(saved.History, h => Assert.Equal("Selim Boreas", h.By));
        Assert.Equal(kuzeyBefore, await kuzey.GetStringAsync("/api/targets", TestContext.Current.CancellationToken));
        Assert.Contains("777000.00", kuzeyBefore, StringComparison.Ordinal);
        Assert.Equal("111000.00", (await boreas.ScorecardAsync()).QuarterTarget);
        Assert.Equal("777000.00", (await kuzey.ScorecardAsync()).QuarterTarget);
    }
}
