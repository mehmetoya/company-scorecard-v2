using System.Net;
using System.Net.Http.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0010, AC-1: the Owner's user list, closed to every other role.</summary>
[Trait("Category", "Integration")]
public sealed class UserListTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Owner_SeesOwnUsers_WithRoleAndStatus_NotTheNeighbors()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var invited = await owner.InviteAsync("davetli.liste@boreas.test", "Viewer");
        var closed = await api.ActiveUserAsync(owner, "kapali.liste@boreas.test", "Sales");
        (await owner.PostUserAsync(closed.Id, "close")).EnsureSuccessStatusCode();

        var users = await owner.UsersAsync();

        // The neighbor's users exist (its own Owner sees them), and none of them is in this list.
        var neighbors = await (await api.SignedInClientAsync(Seed.KuzeyOwner)).UsersAsync();
        Assert.Equal(
            ["ayse@kuzey.test", "can@kuzey.test", "elif@kuzey.test", "kerem@kuzey.test"],
            neighbors.Select(u => u.Email).Order(StringComparer.Ordinal));
        Assert.Equal(
            [
                ("asli@boreas.test", "Aslı Demir", "Sales", "Active"),
                ("davetli.liste@boreas.test", "Lale Çınar", "Viewer", "Invited"),
                ("deniz@boreas.test", "Deniz Ak", "Viewer", "Active"),
                ("kapali.liste@boreas.test", "Lale Çınar", "Sales", "Closed"),
                ("murat@boreas.test", "Murat Kaya", "Finance", "Active"),
                ("ozan@boreas.test", "Ozan Çelik", "Sales", "Active"),
                ("selim@boreas.test", "Selim Boreas", "Owner", "Active"),
            ],
            users.OrderBy(u => u.Email, StringComparer.Ordinal).Select(u => (u.Email, u.DisplayName, u.Role, u.Status)));

        // Only a waiting invitation shows until when its link works.
        Assert.Equal(invited.ExpiresAt, Assert.Single(users, u => u.LinkExpiresAt is not null).LinkExpiresAt);
        Assert.DoesNotContain(users, u => u.LinkExpired);
    }

    [Theory]
    [InlineData(Seed.BoreasSales)]
    [InlineData(Seed.BoreasFinance)]
    [InlineData(Seed.BoreasViewer)]
    public async Task OtherRoles_AreForbidden_OnEveryUserEndpoint(string email)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var target = await owner.UserAsync(Seed.BoreasSales2);
        var before = await owner.GetStringAsync("/api/users", TestContext.Current.CancellationToken);
        var client = await api.SignedInClientAsync(email);

        HttpResponseMessage[] responses =
        [
            await client.GetAsync("/api/users", TestContext.Current.CancellationToken),
            await client.PostInviteAsync("yetkisiz@boreas.test"),
            await client.PutRoleAsync(target.Id, "Viewer"),
            await client.PostUserAsync(target.Id, "invitation"),
            await client.PostUserAsync(target.Id, "close"),
            await client.PostUserAsync(target.Id, "reopen"),
            await client.PostUserAsync(target.Id, "password-link"),
            await client.PostUserAsync(target.Id, "cancel-invitation"),
        ];

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal(before, await owner.GetStringAsync("/api/users", TestContext.Current.CancellationToken));
    }
}
