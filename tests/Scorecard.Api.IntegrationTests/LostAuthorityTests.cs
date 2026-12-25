using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Api.IntegrationTests;

/// <summary>
/// Spec 0010, review round 1 (H-1, M-1): what an Owner made with an authority they no longer have
/// (one-time links, access tokens) stops working with that authority.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LostAuthorityTests : IAsyncLifetime
{
    private const string Second = "ikinci.sahip@boreas.test";
    private readonly HookedApi api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Theory]
    [InlineData("demote", "reset")]
    [InlineData("demote", "invitation")]
    [InlineData("close", "reset")]
    [InlineData("close", "invitation")]
    public async Task LinksOfAnOwner_EndWithTheOwnersAuthority(string change, string link)
    {
        var (owner, secondId, second) = await TwoOwnersAsync();
        var key = await LinkAsync(second, link);
        var colleagues = await LinkAsync(owner, "invitation", "baskasinin@boreas.test");
        Assert.Equal(HttpStatusCode.OK, (await api.OpenLinkAsync(key)).StatusCode);

        await TakeAuthorityAsync(owner, secondId, change);
        var opened = await api.OpenLinkAsync(key);
        var used = await api.SetPasswordAsync(key);

        Assert.Equal((HttpStatusCode.NotFound, "link_invalid"), (opened.StatusCode, await opened.CodeAsync()));
        Assert.Equal((HttpStatusCode.NotFound, "link_invalid"), (used.StatusCode, await used.CodeAsync()));

        // Having the authority back does not bring the link back; another Owner's link was never touched.
        await GiveAuthorityBackAsync(owner, secondId, change);
        Assert.Equal(HttpStatusCode.NotFound, (await api.SetPasswordAsync(key)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await api.SetPasswordAsync(colleagues)).StatusCode);
    }

    [Theory]
    [InlineData("demote")]
    [InlineData("close")]
    public async Task LinkInUse_WhenTheAuthorityEnds_DoesNotSucceed(string change)
    {
        var (owner, secondId, second) = await TwoOwnersAsync();
        var key = await LinkAsync(second, "reset");

        // The link has just been found valid when the whole change runs in between.
        api.Hasher.BeforeNextHash = () => Task.Run(() => TakeAuthorityAsync(owner, secondId, change)).GetAwaiter().GetResult();
        var used = await api.SetPasswordAsync(key);

        Assert.Null(api.Hasher.BeforeNextHash);
        Assert.Equal(HttpStatusCode.NotFound, used.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password)).StatusCode);
    }

    [Fact]
    public async Task LinkUsed_InParallelWithTheDemotion_NeverAfterIt()
    {
        var (owner, secondId, second) = await TwoOwnersAsync();
        for (var round = 0; round < 6; round++)
        {
            var key = await LinkAsync(second, "reset");

            var demotion = owner.PutRoleAsync(secondId, "Viewer");
            var uses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => api.SetPasswordAsync(key)));

            Assert.Equal(HttpStatusCode.OK, (await demotion).StatusCode);
            Assert.InRange(uses.Count(r => r.StatusCode == HttpStatusCode.NoContent), 0, 1);
            Assert.All(uses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.NotFound }));
            Assert.Equal(HttpStatusCode.NotFound, (await api.SetPasswordAsync(key)).StatusCode);

            (await owner.PutRoleAsync(secondId, "Owner")).EnsureSuccessStatusCode();
            second = await api.SignedInWithAsync(Second, UserCalls.NewPassword);
        }
    }

    private async Task<(HttpClient Owner, Guid SecondId, HttpClient Second)> TwoOwnersAsync()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var second = await api.ActiveUserAsync(owner, Second, "Owner");
        return (owner, second.Id, await api.SignedInWithAsync(Second, UserCalls.NewPassword));
    }

    private static async Task<string> LinkAsync(HttpClient creator, string link, string invited = "arka.kapi@boreas.test") =>
        link == "invitation"
            ? (await creator.InviteAsync(invited, "Owner")).Key
            : (await (await creator.PostUserAsync((await creator.UserAsync(Seed.BoreasSales)).Id, "password-link")).ReadLinkAsync()).Key;

    private static async Task TakeAuthorityAsync(HttpClient owner, Guid id, string change) =>
        (await (change == "close" ? owner.PostUserAsync(id, "close") : owner.PutRoleAsync(id, "Viewer"))).EnsureSuccessStatusCode();

    private static async Task GiveAuthorityBackAsync(HttpClient owner, Guid id, string change) =>
        (await (change == "close" ? owner.PostUserAsync(id, "reopen") : owner.PutRoleAsync(id, "Owner"))).EnsureSuccessStatusCode();

    private sealed class HookedApi : ApiFactory
    {
        public HookedHasher Hasher { get; } = new();

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.RemoveAll<IPasswordHasher<AppUser>>();
            services.AddSingleton<IPasswordHasher<AppUser>>(Hasher);
        }
    }

    private sealed class HookedHasher : PasswordHasher<AppUser>
    {
        public Action? BeforeNextHash { get; set; }

        public override string HashPassword(AppUser user, string password)
        {
            if (BeforeNextHash is { } hook)
            {
                BeforeNextHash = null;
                hook();
            }

            return base.HashPassword(user, password);
        }
    }
}
