using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0002, R-5 and AC-5, AC-10: the account lock, counted per e-mail.</summary>
[Trait("Category", "Integration")]
public sealed class LockoutTests : IAsyncLifetime
{
    private const string Wrong = "yanlis-parola-1";

    // A factory per test: these tests move the clock and leave locks behind.
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task FiveFailures_LockEvenCorrectPassword()
    {
        for (var i = 0; i < 5; i++)
        {
            var failure = await api.LoginAsync(Seed.BoreasOwner, Wrong);
            Assert.Equal("invalid_credentials", await failure.CodeAsync());
        }

        var locked = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    [Fact]
    public async Task Lock_ExpiresAfterFifteenMinutes()
    {
        await FailAsync(Seed.BoreasOwner, 5);

        api.Clock.Advance(TimeSpan.FromMinutes(14));
        var stillLocked = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var open = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal("account_locked", await stillLocked.CodeAsync());
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
    }

    [Fact]
    public async Task Success_ResetsCounter()
    {
        await FailAsync(Seed.BoreasOwner, 4);
        var success = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        await FailAsync(Seed.BoreasOwner, 4);

        var stillOpen = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        Assert.Equal(HttpStatusCode.OK, stillOpen.StatusCode);
    }

    /// <summary>B-22: a success deletes the counter row under the attempts still in flight; they must not read that as a lock.</summary>
    [Fact]
    public async Task ParallelCorrectLogins_AreNeverReportedLocked()
    {
        var results = new List<string>();
        for (var round = 0; round < 25; round++)
        {
            var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password)));
            foreach (var response in responses)
            {
                results.Add(response.IsSuccessStatusCode ? "ok" : await response.CodeAsync() ?? "none");
            }
        }

        Assert.All(results, r => Assert.Equal("ok", r));
    }

    [Fact]
    public async Task UnknownEmail_LocksTheSameWay()
    {
        await FailAsync("yok@boreas.test", 5);
        await FailAsync(Seed.BoreasSales, 5);

        var unknown = await api.LoginAsync("yok@boreas.test", ApiFactory.Password);
        var known = await api.LoginAsync(Seed.BoreasSales, ApiFactory.Password);

        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal("account_locked", await unknown.CodeAsync());
        Assert.Equal(await Detail(known), await Detail(unknown));
    }

    [Fact]
    public async Task ParallelFailures_StillLock()
    {
        // Review round 1, H-1: parallel guesses cannot get past the limit. The long wait keeps a
        // starved machine from answering "login_busy" (spec 0011, review round 2, I-2).
        await using var patient = await PatientApi.StartAsync();
        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => patient.LoginAsync(Seed.BoreasFinance, Wrong)));
        var codes = await Task.WhenAll(responses.Select(r => r.CodeAsync()));

        var locked = await patient.LoginAsync(Seed.BoreasFinance, ApiFactory.Password);

        Assert.True(codes.Count(c => c == "invalid_credentials") <= 5, string.Join(",", codes));
        Assert.All(codes, c => Assert.True(c is "invalid_credentials" or "account_locked", c));
        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    // Spec 0011, AC-3 (B-15). The wait for a free slot is long here, so a slow machine cannot
    // turn a waiting request into "login_busy".
    [Fact]
    public async Task FourFailures_ThenParallelCorrectLogins_AllSucceed()
    {
        await using var patient = await PatientApi.StartAsync();
        for (var i = 0; i < 4; i++)
        {
            await patient.LoginAsync(Seed.BoreasOwner, Wrong);
        }

        var codes = await ParallelAsync(patient, Enumerable.Repeat(ApiFactory.Password, 8));

        Assert.All(codes, c => Assert.Equal("ok", c));
    }

    [Fact]
    public async Task TwentyParallelFailures_CheckAtMostFivePasswords()
    {
        await using var patient = await PatientApi.StartAsync();

        var codes = await ParallelAsync(patient, Enumerable.Repeat(Wrong, 20));

        // "invalid_credentials" is the only answer given after a password was checked.
        Assert.Equal(5, codes.Count(c => c == "invalid_credentials"));
        Assert.Equal(15, codes.Count(c => c == "account_locked"));
    }

    [Fact]
    public async Task TwentyParallelCorrectLogins_AreNeverReportedLocked()
    {
        await using var patient = await PatientApi.StartAsync();

        var codes = await ParallelAsync(patient, Enumerable.Repeat(ApiFactory.Password, 20));

        Assert.All(codes, c => Assert.Equal("ok", c));
    }

    [Fact]
    public async Task MixedParallelLogins_StayWithinTheLimit()
    {
        await using var patient = await PatientApi.StartAsync();
        for (var round = 0; round < 5; round++)
        {
            var codes = await ParallelAsync(patient, Enumerable.Range(0, 20).Select(i => i % 5 == 0 ? ApiFactory.Password : Wrong));
            var successes = codes.Count(c => c == "ok");

            // At most five wrong passwords between two successes; no other answer appears.
            Assert.InRange(codes.Count(c => c == "invalid_credentials"), 0, 5 * (successes + 1));
            Assert.All(codes, c => Assert.True(c is "ok" or "invalid_credentials" or "account_locked", c));

            // No slot leaked and no failure was lost: five more wrong passwords always end in a lock.
            for (var i = 0; i < 5; i++)
            {
                await patient.LoginAsync(Seed.BoreasOwner, Wrong);
            }

            Assert.Equal("account_locked", await (await patient.LoginAsync(Seed.BoreasOwner, ApiFactory.Password)).CodeAsync());
            patient.Clock.Advance(TimeSpan.FromMinutes(15));
            Assert.Equal(HttpStatusCode.OK, (await patient.LoginAsync(Seed.BoreasOwner, ApiFactory.Password)).StatusCode);
        }
    }

    [Fact]
    public async Task EquivalentSpelling_SharesTheCounter()
    {
        // Review round 1, H-2: "ſ" (U+017F) reaches the same account as "s"; it is the same counter.
        await FailAsync(Seed.BoreasOwner, 5);

        var locked = await api.LoginAsync("\u017Felim@boreas.te\u017Ft", ApiFactory.Password);

        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    [Fact]
    public async Task UnclosedReservations_ExpireAfterTheLockPeriod()
    {
        // Review round 2, H-1: five attempts reserved but never closed (client hung up, crash).
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var normalizer = scope.ServiceProvider.GetRequiredService<ILookupNormalizer>();
            var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizer.NormalizeEmail(Seed.BoreasOwner)!)));
            var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
            db.LoginThrottle.Add(new LoginThrottleEntry { EmailHash = key, FailedCount = 5, UpdatedAt = api.Clock.GetUtcNow() });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var meanwhile = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        api.Clock.Advance(TimeSpan.FromMinutes(15));
        var after = await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);

        Assert.Equal("account_locked", await meanwhile.CodeAsync());
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    [Fact]
    public async Task Threshold_FromConfiguration()
    {
        // AC-10: the lock threshold comes from configuration.
        await using var twoAttempts = new TwoAttemptsApi();
        await twoAttempts.InitializeAsync();
        await twoAttempts.LoginAsync(Seed.BoreasViewer, Wrong);
        await twoAttempts.LoginAsync(Seed.BoreasViewer, Wrong);

        var locked = await twoAttempts.LoginAsync(Seed.BoreasViewer, ApiFactory.Password);

        Assert.Equal("account_locked", await locked.CodeAsync());
    }

    private async Task FailAsync(string email, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await api.LoginAsync(email, Wrong);
        }
    }

    private static async Task<string?> Detail(HttpResponseMessage response)
    {
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return body.RootElement.GetProperty("detail").GetString();
    }

    private static async Task<string[]> ParallelAsync(ApiFactory target, IEnumerable<string> passwords)
    {
        var responses = await Task.WhenAll(passwords.Select(p => target.LoginAsync(Seed.BoreasOwner, p)));
        return await Task.WhenAll(responses.Select(async r => r.IsSuccessStatusCode ? "ok" : await r.CodeAsync() ?? "none"));
    }

    private sealed class PatientApi : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } =
            new Dictionary<string, string> { ["Auth:AttemptWait"] = "00:01:00" };

        public static async Task<PatientApi> StartAsync()
        {
            var api = new PatientApi();
            await api.InitializeAsync();
            return api;
        }
    }

    private sealed class TwoAttemptsApi : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } =
            new Dictionary<string, string> { ["Auth:MaxFailedAttempts"] = "2" };
    }
}
