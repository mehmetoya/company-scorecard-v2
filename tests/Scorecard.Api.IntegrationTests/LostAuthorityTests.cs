using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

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

    [Theory]
    [InlineData("reset")]
    [InlineData("invitation")]
    public async Task LinksOfAnOwner_EndWhenTheirPasswordIsReset(string link)
    {
        // A stolen session made the link; the reset that ends the session must end the link too.
        var (owner, secondId, second) = await TwoOwnersAsync();
        var key = await LinkAsync(second, link);
        var colleagues = await LinkAsync(owner, "invitation", "baskasinin@boreas.test");
        Assert.Equal(HttpStatusCode.OK, (await api.OpenLinkAsync(key)).StatusCode);

        var reset = await api.SetPasswordAsync(await ResetKeyAsync(owner, secondId));

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.OpenLinkAsync(key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.SetPasswordAsync(key)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await api.SetPasswordAsync(colleagues)).StatusCode);

        // Not an end for the person who was invited: any Owner invites them again.
        if (link == "invitation")
        {
            var invited = await owner.UserAsync("arka.kapi@boreas.test");
            Assert.Equal(("Invited", null), (invited.Status, invited.LinkExpiresAt));
            var renewed = await (await owner.PostUserAsync(invited.Id, "invitation")).ReadLinkAsync();
            Assert.Equal(HttpStatusCode.NoContent, (await api.SetPasswordAsync(renewed.Key)).StatusCode);
        }
    }

    [Fact]
    public async Task EndedLink_DoesNotComeBack_WithAStaleIdentityWrite()
    {
        // Identity writes every column of the user it read: only the concurrency stamp stops it.
        var (owner, secondId, second) = await TwoOwnersAsync();
        var key = await LinkAsync(second, "reset");
        await using var scope = api.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var stale = await users.FindByEmailAsync(Seed.BoreasSales);
        Assert.NotNull(stale?.LinkKeyHash);

        await TakeAuthorityAsync(owner, secondId, "demote");
        var written = await users.UpdateAsync(stale);

        Assert.Equal(["ConcurrencyFailure"], written.Errors.Select(e => e.Code));
        Assert.Equal(HttpStatusCode.NotFound, (await api.OpenLinkAsync(key)).StatusCode);
    }

    [Fact]
    public async Task LinkInUse_WhenItsCreatorsPasswordIsReset_DoesNotSucceed()
    {
        var (owner, secondId, second) = await TwoOwnersAsync();
        var key = await LinkAsync(second, "reset");
        var resetKey = await ResetKeyAsync(owner, secondId);

        HttpStatusCode? reset = null;
        api.Hasher.BeforeNextHash = () => reset = Task.Run(() => api.SetPasswordAsync(resetKey)).GetAwaiter().GetResult().StatusCode;
        var used = await api.SetPasswordAsync(key);

        Assert.Equal(HttpStatusCode.NoContent, reset);
        Assert.Equal(HttpStatusCode.NotFound, used.StatusCode);
    }

    [Fact]
    public async Task Reset_InParallelWithADemotionAndTheUseOfALink_LeavesNoLink()
    {
        var (owner, secondId, second) = await TwoOwnersAsync();
        for (var round = 0; round < 6; round++)
        {
            var key = await LinkAsync(second, "reset");
            var resetKey = await ResetKeyAsync(owner, secondId);

            var reset = api.SetPasswordAsync(resetKey);
            var use = api.SetPasswordAsync(key);
            var demotion = owner.PutRoleAsync(secondId, "Viewer");

            Assert.Equal(HttpStatusCode.NoContent, (await reset).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await demotion).StatusCode);
            Assert.Contains((await use).StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.NotFound });
            Assert.Equal(HttpStatusCode.NotFound, (await api.SetPasswordAsync(key)).StatusCode);

            (await owner.PutRoleAsync(secondId, "Owner")).EnsureSuccessStatusCode();
            second = await api.SignedInWithAsync(Second, UserCalls.NewPassword);
        }
    }

    [Fact]
    public async Task TwoOwners_UseEachOthersLinks_OneSucceeds()
    {
        // Each reset ends the link the other one uses: without the organization lock each would hold
        // its own row and wait for the other's.
        var (owner, secondId, second) = await TwoOwnersAsync();
        var ownerId = (await owner.UserAsync(Seed.BoreasOwner)).Id;
        var ownersPassword = ApiFactory.Password;
        for (var round = 0; round < 8; round++)
        {
            var keys = new[] { await ResetKeyAsync(second, ownerId), await ResetKeyAsync(owner, secondId) };

            var results = await Task.WhenAll(keys.Select(k => api.SetPasswordAsync(k)));

            Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NotFound], results.Select(r => r.StatusCode).Order());
            ownersPassword = results[0].IsSuccessStatusCode ? UserCalls.NewPassword : ownersPassword;
            owner = await api.SignedInWithAsync(Seed.BoreasOwner, ownersPassword);
            second = await api.SignedInWithAsync(Second, UserCalls.NewPassword);
        }
    }

    [Theory]
    [InlineData("reset")]
    [InlineData("close")]
    [InlineData("demote")]
    public async Task OldAccessToken_CannotManageUsers_OnceItsSessionsWereEnded(string change)
    {
        var (owner, secondId, stolen) = await TwoOwnersAsync();
        var salesId = (await owner.UserAsync(Seed.BoreasSales)).Id;
        if (change == "reset")
        {
            var link = await (await owner.PostUserAsync(secondId, "password-link")).ReadLinkAsync();
            (await api.SetPasswordAsync(link.Key)).EnsureSuccessStatusCode();
        }
        else
        {
            await TakeAuthorityAsync(owner, secondId, change);
            await GiveAuthorityBackAsync(owner, secondId, change);
        }

        // An active Owner again, and the token has not expired: only its session is over.
        var before = await owner.GetStringAsync("/api/users", TestContext.Current.CancellationToken);
        var refused = await ManageAsync(stolen, salesId);

        Assert.All(refused, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
        Assert.All(await Task.WhenAll(refused.Select(r => r.CodeAsync())), code => Assert.Equal("session_expired", code));
        Assert.Equal(before, await owner.GetStringAsync("/api/users", TestContext.Current.CancellationToken));

        // The person signs in again and manages users as before.
        var fresh = await api.SignedInWithAsync(Second, UserCalls.NewPassword);
        Assert.All(await ManageAsync(fresh, salesId), r => Assert.True(r.IsSuccessStatusCode));
    }

    [Theory]
    [InlineData("sign-out")]
    [InlineData("reuse")]
    public async Task OldAccessToken_CannotManageUsers_OnceItsOwnSessionEnded(string ending)
    {
        // B-39: one session's end does not change the user's stamp, so the token's own session is asked for too.
        var signIn = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        var cookie = signIn.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("sk_refresh=", StringComparison.Ordinal)).Split(';')[0];
        var ended = WithToken((await signIn.Content.ReadFromJsonAsync<ApiFactory.TokenBody>(TestContext.Current.CancellationToken))!.AccessToken);
        var other = await api.SignedInClientAsync(Seed.BoreasOwner);
        var salesId = (await other.UserAsync(Seed.BoreasSales)).Id;
        Assert.All(await ManageAsync(ended, salesId), r => Assert.True(r.IsSuccessStatusCode));

        if (ending == "sign-out")
        {
            using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
            logout.Headers.Add("Cookie", cookie);
            (await api.CreateHttpsClient(handleCookies: false).SendAsync(logout, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, (await api.RefreshAsync(cookie)).Status);
            api.Clock.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal(HttpStatusCode.Unauthorized, (await api.RefreshAsync(cookie)).Status);
        }

        var before = await other.GetStringAsync("/api/users", TestContext.Current.CancellationToken);
        var refused = await ManageAsync(ended, salesId);

        Assert.All(refused, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
        Assert.All(await Task.WhenAll(refused.Select(r => r.CodeAsync())), code => Assert.Equal("session_expired", code));
        Assert.Equal(before, await other.GetStringAsync("/api/users", TestContext.Current.CancellationToken));
        Assert.All(await ManageAsync(other, salesId), r => Assert.True(r.IsSuccessStatusCode));
    }

    [Fact]
    public async Task AccessTokenAfterARefresh_ManagesUsers()
    {
        var cookie = await api.SignInCookieAsync(Seed.BoreasOwner);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", cookie);
        var refreshed = await api.CreateHttpsClient(handleCookies: false).SendAsync(request, TestContext.Current.CancellationToken);
        var client = WithToken((await refreshed.Content.ReadFromJsonAsync<ApiFactory.TokenBody>(TestContext.Current.CancellationToken))!.AccessToken);

        Assert.All(await ManageAsync(client, (await client.UserAsync(Seed.BoreasSales)).Id), r => Assert.True(r.IsSuccessStatusCode));
    }

    [Theory]
    [InlineData("ses")]
    [InlineData("fam")]
    public async Task AccessTokenWithoutTheSessionClaim_CannotManageUsers(string missing)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var salesId = (await owner.UserAsync(Seed.BoreasSales)).Id;
        var token = new JsonWebToken(owner.DefaultRequestHeaders.Authorization!.Parameter);
        var old = WithToken(new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = token.Issuer,
            Audience = token.Audiences.Single(),
            IssuedAt = token.IssuedAt,
            NotBefore = token.ValidFrom,
            Expires = token.ValidTo,
            Subject = new ClaimsIdentity(token.Claims.Where(c => c.Type is ScorecardClaims.Subject or ScorecardClaims.Tenant or ScorecardClaims.Role || (c.Type is "ses" or "fam" && c.Type != missing))),
            SigningCredentials = new SigningCredentials(AccessTokenIssuer.SigningKey(api.Services.GetRequiredService<IOptions<JwtOptions>>().Value), SecurityAlgorithms.HmacSha256),
        }));

        var read = await old.GetAsync("/api/users", TestContext.Current.CancellationToken);
        var refused = await ManageAsync(old, salesId);

        // The token itself is good; what it lacks is the session it belongs to.
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.All(refused, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
    }

    [Fact]
    public async Task AccessToken_DoesNotCarryTheSecurityStamp()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await using var scope = api.Services.CreateAsyncScope();
        var stamp = await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Users
            .Where(u => u.Email == Seed.BoreasOwner).Select(u => u.SecurityStamp).SingleAsync(TestContext.Current.CancellationToken);

        var claims = new JsonWebToken(owner.DefaultRequestHeaders.Authorization!.Parameter).Claims.ToList();

        Assert.False(string.IsNullOrEmpty(stamp));
        Assert.DoesNotContain(claims, c => c.Value.Contains(stamp, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>One call of each kind of management write; the user is as before afterwards.</summary>
    private static async Task<HttpResponseMessage[]> ManageAsync(HttpClient client, Guid userId) =>
    [
        await client.PostUserAsync(userId, "password-link"),
        await client.PostInviteAsync($"{Guid.NewGuid():N}@boreas.test", "Owner"),
        await client.PutRoleAsync(userId, "Finance"),
        await client.PutRoleAsync(userId, "Sales"),
        await client.PostUserAsync(userId, "close"),
        await client.PostUserAsync(userId, "reopen"),
    ];

    private HttpClient WithToken(string token)
    {
        var client = api.CreateHttpsClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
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

    private static async Task<string> ResetKeyAsync(HttpClient creator, Guid userId) =>
        (await (await creator.PostUserAsync(userId, "password-link")).ReadLinkAsync()).Key;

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
