using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0007 AC-5 (docs/security.md, RBAC matrix, "Hedef"): only the Owner reads and writes targets.</summary>
[Trait("Category", "Integration")]
public sealed class TargetAccessTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData(Seed.BoreasSales)]
    [InlineData(Seed.BoreasFinance)]
    [InlineData(Seed.BoreasViewer)]
    public async Task OtherRoles_CannotReadOrWriteTargets(string email)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var client = await api.SignedInClientAsync(email);
        var before = await owner.TargetsAsync(2027);

        var read = await client.GetAsync("/api/targets", TestContext.Current.CancellationToken);
        var write = await client.SaveTargetsAsync(before.Version, TargetCalls.Months((1, "100")), year: 2027);

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (read.StatusCode, write.StatusCode));
        Assert.Null((await owner.TargetsAsync(2027)).Version);
    }

    [Fact]
    public async Task EveryRole_SeesTheTargetOnTheScorecard()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await (await owner.SaveTargetsAsync((await owner.TargetsAsync()).Version, TargetCalls.Months((11, "170000"), (12, "180000")))).ReadTargetsAsync();

        foreach (var email in new[] { Seed.BoreasOwner, Seed.BoreasSales, Seed.BoreasFinance, Seed.BoreasViewer })
        {
            var scorecard = await (await api.SignedInClientAsync(email)).ScorecardAsync();
            Assert.Equal("350000.00", scorecard.QuarterTarget);
            Assert.Equal([null, null, null, null, "170000.00", "180000.00"], scorecard.LastSixMonths.Select(m => m.Target));
        }
    }
}
