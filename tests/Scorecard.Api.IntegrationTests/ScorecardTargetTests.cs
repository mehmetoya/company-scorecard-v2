using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;

namespace Scorecard.Api.IntegrationTests;

/// <summary>
/// Spec 0007 AC-3, AC-8: the scorecard's quarter target and percent. Collections arrive with spec
/// 0006, so the percent is proven over supplied sources (plan 0007, R-11).
/// </summary>
[Trait("Category", "Integration")]
public sealed class ScorecardTargetTests(ApiFactory api, ScorecardTargetTests.SuppliedApi supplied) : IClassFixture<ApiFactory>, IClassFixture<ScorecardTargetTests.SuppliedApi>
{
    private static readonly Period December = new(2026, 12);

    [Fact]
    public async Task QuarterTarget_IsTheSumOfMonths_NotTheManualQuarter()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var months = TargetCalls.Months((6, "9"), (7, "130000"), (10, "150000"), (11, "170000"), (12, "180000"));

        await (await owner.SaveTargetsAsync(null, months, TargetCalls.Quarters((4, "520000")))).ReadTargetsAsync();

        var scorecard = await owner.ScorecardAsync();
        Assert.Equal(("500000.00", "0.00", 0L), (scorecard.QuarterTarget, scorecard.QuarterActual, scorecard.QuarterPercent));
        Assert.Equal(["130000.00", null, null, "150000.00", "170000.00", "180000.00"], scorecard.LastSixMonths.Select(m => m.Target));
    }

    [Fact]
    public async Task Percent_FromSuppliedTargetsAndCollections()
    {
        // September's collection lies outside the quarter: 135 000 + 180 000 + 99 000,50 of 500 000.
        supplied.Sources = new(
            [new(December.AddMonths(-2), new(150_000m)), new(December.AddMonths(-1), new(170_000m)), new(December, new(180_000m))],
            [new(December.AddMonths(-3), new(160_000m)), new(December.AddMonths(-2), new(135_000m)), new(December.AddMonths(-1), new(180_000m)), new(December, new(99_000.50m))],
            [],
            [],
            []);

        var scorecard = await (await supplied.SignedInClientAsync(Seed.BoreasOwner)).ScorecardAsync();

        Assert.Equal(("500000.00", "414000.50", 83L), (scorecard.QuarterTarget, scorecard.QuarterActual, scorecard.QuarterPercent));
    }

    [Theory]
    [InlineData(true, "0.00")]
    [InlineData(false, null)]
    public async Task ZeroOrMissingTarget_HasNoPercent(bool zeroTarget, string? target)
    {
        supplied.Sources = new(zeroTarget ? [new(December, Money.Zero)] : [], [new(December, new(100m))], [], [], []);

        var scorecard = await (await supplied.SignedInClientAsync(Seed.BoreasOwner)).ScorecardAsync();

        Assert.Equal((target, "100.00", (long?)null), (scorecard.QuarterTarget, scorecard.QuarterActual, scorecard.QuarterPercent));
    }

    public sealed class SuppliedApi : ApiFactory
    {
        public ScorecardSources Sources { get; set; } = new([], [], [], [], []);

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.RemoveAll<IScorecardReadModel>();
            services.AddSingleton<IScorecardReadModel>(new Supplied(this));
        }

        private sealed class Supplied(SuppliedApi owner) : IScorecardReadModel
        {
            public Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken) => Task.FromResult(owner.Sources);
        }
    }
}
