using System.Data.Common;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0002, R-1…R-4: rotation, reuse detection, the two-tab grace window, the 14-day chain.</summary>
[Trait("Category", "Integration")]
public sealed class RefreshRotationTests : IAsyncLifetime
{
    // A factory per test: these tests move the clock.
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Refresh_IssuesNewToken_OldTokenRejectedAfterGrace()
    {
        var first = await api.SignInCookieAsync(Seed.BoreasOwner);

        var (status, second) = await api.RefreshAsync(first);
        api.Clock.Advance(TimeSpan.FromSeconds(31));
        var (nextStatus, _) = await api.RefreshAsync(second!);
        var (oldStatus, _) = await api.RefreshAsync(first);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotEqual(first, second);
        Assert.Equal(HttpStatusCode.OK, nextStatus);
        Assert.Equal(HttpStatusCode.Unauthorized, oldStatus);
    }

    [Fact]
    public async Task Reuse_AfterGrace_RevokesWholeFamily()
    {
        var first = await api.SignInCookieAsync(Seed.BoreasOwner);
        var (_, second) = await api.RefreshAsync(first);
        api.Clock.Advance(TimeSpan.FromSeconds(31));

        var (reuse, _) = await api.RefreshAsync(first);
        var (latest, _) = await api.RefreshAsync(second!);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse);
        Assert.Equal(HttpStatusCode.Unauthorized, latest);
    }

    [Fact]
    public async Task Reuse_DoesNotTouchOtherSignInOrTenant()
    {
        var stolen = await api.SignInCookieAsync(Seed.BoreasOwner);
        var otherDevice = await api.SignInCookieAsync(Seed.BoreasOwner);
        var neighbor = await api.SignInCookieAsync(Seed.KuzeyOwner);
        await api.RefreshAsync(stolen);
        api.Clock.Advance(TimeSpan.FromSeconds(31));

        var (reuse, _) = await api.RefreshAsync(stolen);
        var (other, _) = await api.RefreshAsync(otherDevice);
        var (kuzey, _) = await api.RefreshAsync(neighbor);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse);
        Assert.Equal(HttpStatusCode.OK, other);
        Assert.Equal(HttpStatusCode.OK, kuzey);
    }

    [Fact]
    public async Task SecondRefresh_WithinGrace_Succeeds()
    {
        var first = await api.SignInCookieAsync(Seed.BoreasOwner);
        var (_, tabA) = await api.RefreshAsync(first);
        api.Clock.Advance(TimeSpan.FromSeconds(10));

        var (status, tabB) = await api.RefreshAsync(first);
        var (a, _) = await api.RefreshAsync(tabA!);
        var (b, _) = await api.RefreshAsync(tabB!);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(HttpStatusCode.OK, a);
        Assert.Equal(HttpStatusCode.OK, b);
    }

    [Theory]
    [InlineData(29, HttpStatusCode.OK)]
    [InlineData(30, HttpStatusCode.OK)]
    [InlineData(31, HttpStatusCode.Unauthorized)]
    public async Task GraceBoundary_29sAccepted_31sReuse(int seconds, HttpStatusCode expected)
    {
        var first = await api.SignInCookieAsync(Seed.BoreasOwner);
        await api.RefreshAsync(first);
        api.Clock.Advance(TimeSpan.FromSeconds(seconds));

        var (status, _) = await api.RefreshAsync(first);

        Assert.Equal(expected, status);
    }

    [Fact]
    public async Task ConcurrentRefresh_BothSucceed()
    {
        var first = await api.SignInCookieAsync(Seed.BoreasOwner);

        var results = await Task.WhenAll(api.RefreshAsync(first), api.RefreshAsync(first), api.RefreshAsync(first));
        var follow = await Task.WhenAll(results.Select(r => api.RefreshAsync(r.Cookie!)));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.Status));
        Assert.All(follow, r => Assert.Equal(HttpStatusCode.OK, r.Status));
    }

    [Fact]
    public async Task Family_ExpiresFourteenDaysAfterSignIn()
    {
        var cookie = await api.SignInCookieAsync(Seed.BoreasOwner);
        for (var day = 1; day <= 13; day++)
        {
            api.Clock.Advance(TimeSpan.FromDays(1));
            var (status, next) = await api.RefreshAsync(cookie);
            Assert.Equal(HttpStatusCode.OK, status);
            cookie = next!;
        }

        api.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        var (expired, _) = await api.RefreshAsync(cookie);

        Assert.Equal(HttpStatusCode.Unauthorized, expired);
    }

    [Fact]
    public async Task RevokedDuringRefresh_NewTokenDoesNotOutliveTheFamily()
    {
        // Spec 0002 review round 1, L-1 (B-17): the chain is revoked just before the refresh inserts
        // its new token, so the revocation could not see that row.
        await using var racing = new RacingApi();
        await racing.InitializeAsync();
        var cookie = await racing.SignInCookieAsync(Seed.BoreasOwner);
        racing.Race.RevokeBeforeNextSave(async () =>
        {
            await using var scope = racing.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IRefreshTokenStore>().RevokeFamilyAsync(cookie.Split('=')[1], CancellationToken.None);
        });

        var (status, _) = await racing.RefreshAsync(cookie);

        await using var check = racing.Services.CreateAsyncScope();
        var tokens = await check.ServiceProvider.GetRequiredService<ScorecardDbContext>().RefreshTokens.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Equal(2, tokens.Count);
        Assert.All(tokens, t => Assert.NotNull(t.RevokedAt));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UserRevokedBetweenReadAndWrite_NoTokenIsWritten(bool sibling)
    {
        // Spec 0010 review round 1, L-1: the refresh has read a good token and user; the role change
        // ends the user's sessions before the refresh writes its new token.
        await using var racing = new RacingApi();
        await racing.InitializeAsync();
        var owner = await racing.SignedInClientAsync(Seed.BoreasOwner);
        var sales = await owner.UserAsync(Seed.BoreasSales);
        var cookie = await racing.SignInCookieAsync(Seed.BoreasSales);
        if (sibling)
        {
            Assert.Equal(HttpStatusCode.OK, (await racing.RefreshAsync(cookie)).Status);
        }

        var before = await TokensOfAsync(racing, sales.Id);
        HttpStatusCode? changed = null;
        racing.BeforeUserLock.Run(async () => changed = (await owner.PutRoleAsync(sales.Id, "Finance")).StatusCode);
        var (status, next) = await racing.RefreshAsync(cookie);
        var after = await TokensOfAsync(racing, sales.Id);

        Assert.Equal(HttpStatusCode.OK, changed);
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.True(string.IsNullOrEmpty(next?.Split('=')[1]));
        Assert.Equal(before.Select(t => t.Id), after.Select(t => t.Id));
        Assert.All(after, t => Assert.NotNull(t.RevokedAt));
    }

    private static async Task<List<RefreshToken>> TokensOfAsync(ApiFactory api, Guid userId)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().RefreshTokens.AsNoTracking()
            .Where(t => t.UserId == userId).OrderBy(t => t.Id).ToListAsync(TestContext.Current.CancellationToken);
    }

    private sealed class RacingApi : ApiFactory
    {
        public RaceInterceptor Race { get; } = new();

        public UserLockInterceptor BeforeUserLock { get; } = new();

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.ConfigureDbContext<ScorecardDbContext>(o => o.AddInterceptors(Race, BeforeUserLock));
    }

    /// <summary>Runs one other request's work right before the next statement that locks a user's row.</summary>
    private sealed class UserLockInterceptor : DbCommandInterceptor
    {
        private Func<Task>? other;

        public void Run(Func<Task> work) => other = work;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("UPDATE \"AspNetUsers\"", StringComparison.Ordinal) && Interlocked.Exchange(ref other, null) is { } work)
            {
                await work();
            }

            return result;
        }
    }

    /// <summary>Runs one other request's work right before the next save.</summary>
    private sealed class RaceInterceptor : SaveChangesInterceptor
    {
        private Func<Task>? other;

        public void RevokeBeforeNextSave(Func<Task> work) => other = work;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref other, null) is { } work)
            {
                await work();
            }

            return result;
        }
    }
}
