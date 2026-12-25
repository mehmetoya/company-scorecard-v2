using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0010, AC-6: the reset link, and what a new password ends.</summary>
[Trait("Category", "Integration")]
public sealed class PasswordResetTests : IAsyncLifetime
{
    private readonly HookedApi api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Link_WorksOnce_AndForTwentyFourHours()
    {
        var first = await ResetLinkAsync();
        api.Clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1));
        var lastSecond = await api.OpenLinkAsync(first.Key);
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        var expired = await api.SetPasswordAsync(first.Key);

        var second = await ResetLinkAsync();
        var third = await ResetLinkAsync();
        var replaced = await api.SetPasswordAsync(second.Key);
        var used = await api.SetPasswordAsync(third.Key);
        var again = await api.SetPasswordAsync(third.Key, "bir-baska-parola");

        Assert.Equal(new LinkViewDto("PasswordReset", Seed.BoreasSales, Seed.BoreasName, "Selim Boreas", "Sales"), await lastSecond.Content.ReadFromJsonAsync<LinkViewDto>(TestContext.Current.CancellationToken));
        Assert.Equal(
            [HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NoContent, HttpStatusCode.NotFound],
            new[] { expired.StatusCode, replaced.StatusCode, used.StatusCode, again.StatusCode });
        Assert.Equal(HttpStatusCode.OK, (await api.LoginAsync(Seed.BoreasSales, UserCalls.NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Reset_EndsOldPasswordAndEverySession()
    {
        var phone = await api.SignInCookieAsync(Seed.BoreasSales);
        var laptop = await api.SignInCookieAsync(Seed.BoreasSales);
        var colleague = await api.SignInCookieAsync(Seed.BoreasSales2);
        var link = await ResetLinkAsync();

        // Making the link ends nothing; using it does.
        var (beforeUse, phoneNext) = await api.RefreshAsync(phone);
        (await api.SetPasswordAsync(link.Key)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.OK, beforeUse);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.RefreshAsync(phoneNext!)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.RefreshAsync(laptop)).Status);
        Assert.Equal(HttpStatusCode.OK, (await api.RefreshAsync(colleague)).Status);
        Assert.Equal("invalid_credentials", await (await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password)).CodeAsync());
        Assert.Equal(HttpStatusCode.OK, (await api.LoginAsync(Seed.BoreasSales, UserCalls.NewPassword)).StatusCode);
    }

    [Fact]
    public async Task SignInRacingTheReset_LeavesNoSession()
    {
        var link = await ResetLinkAsync();

        // The old password has just been found right when the whole reset runs in between.
        HttpStatusCode? reset = null;
        api.Hasher.AfterNextSuccess = () => reset = Task.Run(() => api.SetPasswordAsync(link.Key)).GetAwaiter().GetResult().StatusCode;
        var racing = await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.NoContent, reset);
        Assert.Equal((HttpStatusCode.Unauthorized, "invalid_credentials"), (racing.StatusCode, await racing.CodeAsync()));
        Assert.False(racing.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Reset_UnlocksTheAccount()
    {
        var link = await ResetLinkAsync();
        for (var i = 0; i < 5; i++)
        {
            await api.LoginAsync(Seed.BoreasSales, "yanlis-parola-1");
        }

        var locked = await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password);
        (await api.SetPasswordAsync(link.Key)).EnsureSuccessStatusCode();

        Assert.Equal("account_locked", await locked.CodeAsync());

        // The count starts again too: four wrong attempts do not lock.
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("invalid_credentials", await (await api.LoginAsync(Seed.BoreasSales, "yanlis-parola-1")).CodeAsync());
        }

        Assert.Equal(HttpStatusCode.OK, (await api.LoginAsync(Seed.BoreasSales, UserCalls.NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Reset_KeepsCountingAttemptsInFlight()
    {
        var link = await ResetLinkAsync();
        await api.LoginAsync(Seed.BoreasSales, "yanlis-parola-1");
        await using var scope = api.Services.CreateAsyncScope();
        var state = await scope.ServiceProvider.GetRequiredService<ILoginThrottle>().BeginAttemptAsync(Seed.BoreasSales, TestContext.Current.CancellationToken);

        (await api.SetPasswordAsync(link.Key)).EnsureSuccessStatusCode();

        // Spec 0011, R-3: the failure is forgotten, the open attempt still holds its slot.
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        var row = await db.LoginThrottle.AsNoTracking().SingleAsync(e => e.FailedCount > 0 || e.PendingCount > 0 || e.LockedUntil != null, TestContext.Current.CancellationToken);
        Assert.Equal(LockState.Open, state);
        Assert.Equal((0, 1, null), (row.FailedCount, row.PendingCount, row.LockedUntil));
    }

    private async Task<UserLinkDto> ResetLinkAsync()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var user = await owner.UserAsync(Seed.BoreasSales);
        var link = await (await owner.PostUserAsync(user.Id, "password-link")).ReadLinkAsync();
        Assert.Equal(api.Clock.GetUtcNow().AddHours(24), link.ExpiresAt);
        return link;
    }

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
        public Action? AfterNextSuccess { get; set; }

        public override PasswordVerificationResult VerifyHashedPassword(AppUser user, string hashedPassword, string providedPassword)
        {
            var result = base.VerifyHashedPassword(user, hashedPassword, providedPassword);
            if (result == PasswordVerificationResult.Success && AfterNextSuccess is { } hook)
            {
                AfterNextSuccess = null;
                hook();
            }

            return result;
        }
    }
}
