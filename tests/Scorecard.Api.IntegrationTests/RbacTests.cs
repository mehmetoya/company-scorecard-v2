using System.Net;
using System.Text.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class RbacTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData(Seed.BoreasOwner, "Owner")]
    [InlineData(Seed.BoreasSales, "Sales")]
    [InlineData(Seed.BoreasFinance, "Finance")]
    [InlineData(Seed.BoreasViewer, "Viewer")]
    public async Task Scorecard_EveryRole_CanRead(string email, string role)
    {
        var client = await api.SignedInClientAsync(email);

        var scorecard = await client.GetAsync("/api/scorecard", TestContext.Current.CancellationToken);
        using var me = JsonDocument.Parse(await client.GetStringAsync("/api/me", TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.OK, scorecard.StatusCode);
        Assert.Equal(role, me.RootElement.GetProperty("role").GetString());
    }
}
