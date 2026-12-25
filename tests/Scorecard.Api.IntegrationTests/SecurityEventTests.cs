using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0002, R-8 and AC-8: lock and reuse are recorded, without secrets.</summary>
[Trait("Category", "Integration")]
public sealed class SecurityEventTests : IAsyncLifetime
{
    private readonly LoggingApi api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Lockout_And_Reuse_AreLogged_WithoutSecrets()
    {
        for (var i = 0; i < 5; i++)
        {
            await api.LoginAsync(Seed.BoreasFinance, "yanlis-parola-1");
        }

        var cookie = await api.SignInCookieAsync(Seed.KuzeyOwner);
        await api.RefreshAsync(cookie);
        api.Clock.Advance(TimeSpan.FromSeconds(31));
        await api.RefreshAsync(cookie);

        api.Clock.Advance(TimeSpan.FromMinutes(15));
        await api.LoginAsync(Seed.BoreasFinance, ApiFactory.Password);

        var events = api.Services.GetFakeLogCollector().GetSnapshot().Where(r => r.Id.Name == "SecurityEvent").ToList();
        var locked = Assert.Single(events, e => Field(e, "Kind") == "AccountLocked");
        var reuse = Assert.Single(events, e => Field(e, "Kind") == "RefreshReuseDetected");
        var unlocked = Assert.Single(events, e => Field(e, "Kind") == "AccountUnlocked");
        Assert.Equal(DevSeed.BoreasId.ToString(), Field(unlocked, "TenantId"));
        Assert.Equal(DevSeed.BoreasId.ToString(), Field(locked, "TenantId"));
        Assert.Equal(DevSeed.KuzeyId.ToString(), Field(reuse, "TenantId"));
        Assert.False(string.IsNullOrEmpty(Field(reuse, "UserId")));
        Assert.All(events, e =>
        {
            Assert.DoesNotContain("@", e.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("yanlis-parola-1", e.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(cookie.Split('=')[1], e.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task LockExpiry_ParallelLogins_RecordUnlockOnce()
    {
        // Spec 0011, AC-3 (B-15): requests that fill the counter right after the lock ends must not
        // swallow the event, nor repeat it.
        for (var round = 1; round <= 5; round++)
        {
            for (var i = 0; i < 5; i++)
            {
                await api.LoginAsync(Seed.BoreasFinance, "yanlis-parola-1");
            }

            api.Clock.Advance(TimeSpan.FromMinutes(15));
            await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => api.LoginAsync(Seed.BoreasFinance, ApiFactory.Password)));

            var unlocked = api.Services.GetFakeLogCollector().GetSnapshot()
                .Count(r => r.Id.Name == "SecurityEvent" && Field(r, "Kind") == "AccountUnlocked");
            Assert.Equal(round, unlocked);
        }
    }

    private static string? Field(FakeLogRecord record, string name) =>
        record.StructuredState?.FirstOrDefault(p => p.Key == name).Value;

    private sealed class LoggingApi : ApiFactory
    {
        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddLogging(b => b.AddFakeLogging());
    }
}
