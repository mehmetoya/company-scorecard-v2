using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class TenantQueryFilterTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private ScorecardDbContext ContextFor(Guid tenantId)
    {
        var options = api.Services.CreateScope().ServiceProvider.GetRequiredService<DbContextOptions<ScorecardDbContext>>();
        return new ScorecardDbContext(options, new FixedTenant(tenantId));
    }

    [Fact]
    public async Task OtherTenantEntity_IsNotFound()
    {
        await using var boreas = ContextFor(DevSeed.BoreasId);

        var kuzeyOrg = await boreas.Organizations.FirstOrDefaultAsync(o => o.Id == DevSeed.KuzeyId, TestContext.Current.CancellationToken);
        var visible = await boreas.Organizations.Select(o => o.Id).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Null(kuzeyOrg);
        Assert.Equal([DevSeed.BoreasId], visible);
    }

    [Fact]
    public async Task NoTenant_SeesNothing()
    {
        await using var anonymous = ContextFor(Guid.Empty);

        Assert.Equal(0, await anonymous.Organizations.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SameContextType_SwitchingTenant_DoesNotReuseFirstTenant()
    {
        // Known trap 1: a filter that captured the first tenant would answer Boreas here.
        await using (var first = ContextFor(DevSeed.BoreasId))
        {
            _ = await first.Organizations.CountAsync(TestContext.Current.CancellationToken);
        }

        await using var second = ContextFor(DevSeed.KuzeyId);
        var visible = await second.Organizations.Select(o => o.Id).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal([DevSeed.KuzeyId], visible);
    }

    private sealed class FixedTenant(Guid tenantId) : ITenantContext
    {
        public bool IsAuthenticated => tenantId != Guid.Empty;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => tenantId;

        public Role Role => Role.Owner;
    }
}
