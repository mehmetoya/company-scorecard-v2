using System.Net;
using System.Text.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0010, AC-4: role changes and the last active Owner.</summary>
[Trait("Category", "Integration")]
public sealed class UserRoleTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task RoleChange_EndsSessions_NextSignInHasNewRole()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var sales = await owner.UserAsync(Seed.BoreasSales);
        var cookie = await api.SignInCookieAsync(Seed.BoreasSales);
        var otherUsersCookie = await api.SignInCookieAsync(Seed.BoreasSales2);

        var unchanged = await owner.PutRoleAsync(sales.Id, "Sales");
        var (stillOpen, rotated) = await api.RefreshAsync(cookie);
        var changed = await owner.PutRoleAsync(sales.Id, "Finance");

        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        Assert.Equal(HttpStatusCode.OK, stillOpen);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.RefreshAsync(rotated!)).Status);
        Assert.Equal(HttpStatusCode.OK, (await api.RefreshAsync(otherUsersCookie)).Status);
        using var me = JsonDocument.Parse(await (await api.SignedInClientAsync(Seed.BoreasSales)).GetStringAsync("/api/me", TestContext.Current.CancellationToken));
        Assert.Equal("Finance", me.RootElement.GetProperty("role").GetString());
    }

    [Fact]
    public async Task LastActiveOwner_CannotBeDemotedOrClosed()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var self = await owner.UserAsync(Seed.BoreasOwner);

        // An invited Owner has no password yet, a closed one cannot sign in: neither counts.
        await owner.InviteAsync("sahip.davetli@boreas.test", "Owner");
        var closed = await api.ActiveUserAsync(owner, "sahip.kapali@boreas.test", "Owner");
        (await owner.PostUserAsync(closed.Id, "close")).EnsureSuccessStatusCode();

        HttpResponseMessage[] refused = [await owner.PutRoleAsync(self.Id, "Sales"), await owner.PostUserAsync(self.Id, "close")];

        foreach (var response in refused)
        {
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("last_owner", body.RootElement.GetProperty("code").GetString());
            Assert.StartsWith("Kurumda en az bir etkin Sahip kalmalı.", body.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
        }

        Assert.Equal(("Owner", "Active"), ((await owner.UserAsync(Seed.BoreasOwner)).Role, (await owner.UserAsync(Seed.BoreasOwner)).Status));

        // With a second active Owner the first may step down.
        (await owner.PostUserAsync(closed.Id, "reopen")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await owner.PutRoleAsync(self.Id, "Sales")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoOwners_DemoteEachOther_OneStays(bool eachOneself)
    {
        const string Second = "ikinci.sahip@boreas.test";
        var setup = await api.SignedInClientAsync(Seed.BoreasOwner);
        var first = await setup.UserAsync(Seed.BoreasOwner);
        var second = await api.ActiveUserAsync(setup, Second, "Owner");

        for (var round = 0; round < 5; round++)
        {
            var asFirst = await api.SignedInClientAsync(Seed.BoreasOwner);
            var asSecond = await api.SignedInWithAsync(Second, UserCalls.NewPassword);

            var responses = await Task.WhenAll(
                asFirst.PutRoleAsync(eachOneself ? first.Id : second.Id, "Sales"),
                asSecond.PutRoleAsync(eachOneself ? second.Id : first.Id, "Sales"));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            var refused = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
            Assert.Equal(eachOneself ? "last_owner" : "forbidden", await refused.CodeAsync());
            var left = Assert.Single(await asFirst.UsersAsync(), u => u is { Role: "Owner", Status: "Active" });

            // Two Owners again for the next round.
            var survivor = left.Id == first.Id ? asFirst : asSecond;
            (await survivor.PutRoleAsync(left.Id == first.Id ? second.Id : first.Id, "Owner")).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task DemotedOwner_CannotManageUsers_WithTheOldAccessToken()
    {
        const string Second = "dusurulen@boreas.test";
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var second = await api.ActiveUserAsync(owner, Second, "Owner");
        var sales = await owner.UserAsync(Seed.BoreasSales);
        var demoted = await api.SignedInWithAsync(Second, UserCalls.NewPassword);
        (await owner.PutRoleAsync(second.Id, "Viewer")).EnsureSuccessStatusCode();
        var before = await owner.GetStringAsync("/api/users", TestContext.Current.CancellationToken);

        HttpResponseMessage[] responses =
        [
            await demoted.PutRoleAsync(second.Id, "Owner"),
            await demoted.PostInviteAsync("arka.kapi@boreas.test", "Owner"),
            await demoted.PostUserAsync(sales.Id, "close"),
            await demoted.PostUserAsync(sales.Id, "password-link"),
        ];

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal(before, await owner.GetStringAsync("/api/users", TestContext.Current.CancellationToken));
    }
}
