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

        // B-12: the neighbor's row really exists, so "not found" below is the filter's doing.
        Assert.True(await boreas.Organizations.IgnoreQueryFilters().AnyAsync(o => o.Id == DevSeed.KuzeyId, TestContext.Current.CancellationToken));
        var kuzeyOrg = await boreas.Organizations.FirstOrDefaultAsync(o => o.Id == DevSeed.KuzeyId, TestContext.Current.CancellationToken);
        var visible = await boreas.Organizations.Select(o => o.Id).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Null(kuzeyOrg);
        Assert.Equal([DevSeed.BoreasId], visible);
    }

    [Fact]
    public async Task OtherTenantQuote_ExistsButIsNotVisible()
    {
        await using var boreas = ContextFor(DevSeed.BoreasId);
        var ct = TestContext.Current.CancellationToken;

        // B-12: first prove Kuzey's quote, revision and customer exist (filter bypassed in test code only)…
        var kuzeyQuote = await boreas.Quotes.IgnoreQueryFilters().FirstAsync(q => q.TenantId == DevSeed.KuzeyId, ct);
        Assert.True(await boreas.QuoteRevisions.IgnoreQueryFilters().AnyAsync(r => r.QuoteId == kuzeyQuote.Id, ct));
        Assert.True(await boreas.Customers.IgnoreQueryFilters().AnyAsync(c => c.TenantId == DevSeed.KuzeyId, ct));

        // …then that Boreas' context sees none of them, by id or by listing.
        Assert.Null(await boreas.Quotes.FirstOrDefaultAsync(q => q.Id == kuzeyQuote.Id, ct));
        Assert.False(await boreas.QuoteRevisions.AnyAsync(r => r.QuoteId == kuzeyQuote.Id, ct));
        Assert.All(await boreas.Quotes.ToListAsync(ct), q => Assert.Equal(DevSeed.BoreasId, q.TenantId));
        Assert.All(await boreas.Customers.ToListAsync(ct), c => Assert.Equal(DevSeed.BoreasId, c.TenantId));
        Assert.All(await boreas.QuoteSequences.ToListAsync(ct), s => Assert.Equal(DevSeed.BoreasId, s.TenantId));
        Assert.NotEmpty(await boreas.Quotes.ToListAsync(ct));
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
