using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0010, AC-8: the event log, the key's secrecy, one answer for every bad link, the address limit.</summary>
[Trait("Category", "Integration")]
public sealed class UserLinkSecurityTests
{
    [Fact]
    public async Task EveryChange_IsLogged_WithActorBeforeAfter()
    {
        await using var api = await StartAsync(new ApiFactory());
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var ownerId = await owner.UserIdAsync();
        var invitation = await owner.InviteAsync("olay@boreas.test", "Sales");
        var id = invitation.User.Id;

        api.Clock.Advance(TimeSpan.FromSeconds(1));
        var renewed = await (await owner.PostUserAsync(id, "invitation")).ReadLinkAsync();
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        (await api.SetPasswordAsync(renewed.Key)).EnsureSuccessStatusCode();
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        (await owner.PutRoleAsync(id, "Finance")).EnsureSuccessStatusCode();
        (await owner.PutRoleAsync(id, "Finance")).EnsureSuccessStatusCode();
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        (await owner.PostUserAsync(id, "close")).EnsureSuccessStatusCode();
        (await owner.PostUserAsync(id, "close")).EnsureSuccessStatusCode();
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        (await owner.PostUserAsync(id, "reopen")).EnsureSuccessStatusCode();
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        var reset = await (await owner.PostUserAsync(id, "password-link")).ReadLinkAsync();
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        (await api.SetPasswordAsync(reset.Key)).EnsureSuccessStatusCode();

        await using var db = api.DbOf(DevSeed.BoreasId);
        var events = await db.EventLog.Where(e => e.EntityType == "User" && e.EntityId == id).OrderBy(e => e.OccurredAt).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(
            [
                ("user.invited", null, "Invited Sales", ownerId),
                ("user.reinvited", "Invited Sales", "Invited Sales", ownerId),
                ("user.activated", "Invited Sales", "Active Sales", id),
                ("user.role_changed", "Active Sales", "Active Finance", ownerId),
                ("user.closed", "Active Finance", "Closed Finance", ownerId),
                ("user.reopened", "Closed Finance", "Active Finance", ownerId),
                ("user.reset_link_created", "Active Finance", "Active Finance", ownerId),
                ("user.password_reset", "Active Finance", "Active Finance", id),
            ],
            events.Select(e => (e.EventType, e.Before, e.After, e.ActorUserId)));

        // The neighbor's log has none of them.
        await using var neighbor = api.DbOf(DevSeed.KuzeyId);
        Assert.False(await neighbor.EventLog.AnyAsync(e => e.EntityId == id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Key_IsNowhereInLogsEventLogOrDatabase()
    {
        await using var api = await StartAsync(new LoggingApi());
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var invitation = await owner.InviteAsync("gizli@boreas.test");
        var sales = await owner.UserAsync(Seed.BoreasSales);
        var reset = await (await owner.PostUserAsync(sales.Id, "password-link")).ReadLinkAsync();
        await api.OpenLinkAsync(invitation.Key);
        await api.SetPasswordAsync(invitation.Key, "kisa");

        // While both links are open: their hashes are stored, the keys are not.
        var open = await DumpAsync(api);
        await api.SetPasswordAsync(invitation.Key);
        await api.SetPasswordAsync(invitation.Key);
        await api.SetPasswordAsync(reset.Key);
        var after = await DumpAsync(api);
        var logs = string.Join('\n', api.Services.GetFakeLogCollector().GetSnapshot().Select(r => $"{r.Message} {string.Join(' ', (r.StructuredState ?? []).Select(p => p.Value))} {r.Exception}"));

        Assert.Contains("/api/auth/password", logs, StringComparison.Ordinal);
        foreach (var key in new[] { invitation.Key, reset.Key })
        {
            Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))), open, StringComparison.Ordinal);
            Assert.DoesNotContain(key, open, StringComparison.Ordinal);
            Assert.DoesNotContain(key, after, StringComparison.Ordinal);
            Assert.DoesNotContain(key, logs, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(UserCalls.NewPassword, logs + after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownExpiredUsed_AnswerTheSame()
    {
        await using var api = await StartAsync(new ApiFactory());
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var expired = await owner.InviteAsync("dolmus@boreas.test");
        api.Clock.Advance(TimeSpan.FromDays(7));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var used = await owner.InviteAsync("kullanilmis@boreas.test");
        (await api.SetPasswordAsync(used.Key)).EnsureSuccessStatusCode();
        var closed = await owner.InviteAsync("kapatilmis@boreas.test");
        (await owner.PostUserAsync(closed.User.Id, "close")).EnsureSuccessStatusCode();
        string?[] keys = ["bilinmeyen-anahtar", expired.Key, used.Key, closed.Key, "", null];

        var opened = new List<string>();
        var set = new List<string>();
        foreach (var key in keys)
        {
            opened.Add(await AnswerAsync(await api.OpenLinkAsync(key)));
            set.Add(await AnswerAsync(await api.SetPasswordAsync(key)));
        }

        Assert.Single(opened.Distinct(StringComparer.Ordinal));
        Assert.Single(set.Distinct(StringComparer.Ordinal));
        Assert.StartsWith("404 ", opened[0], StringComparison.Ordinal);
        Assert.Contains("code=link_invalid", opened[0], StringComparison.Ordinal);
        Assert.Equal(opened[0], set[0]);
    }

    [Fact]
    public async Task LinkEndpoints_ShareTheSignInLimit()
    {
        await using var api = await StartAsync(new LimitedApi());

        // Three permits: one each for the sign-in, the opened link and the new password.
        await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password);
        var open = await api.OpenLinkAsync("bilinmeyen");
        var set = await api.SetPasswordAsync("bilinmeyen");
        HttpResponseMessage[] limited = [await api.OpenLinkAsync("bilinmeyen"), await api.SetPasswordAsync("bilinmeyen"), await api.LoginAsync(Seed.BoreasOwner, ApiFactory.Password)];

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound], new[] { open.StatusCode, set.StatusCode });
        foreach (var response in limited)
        {
            Assert.Equal((HttpStatusCode.TooManyRequests, "rate_limited"), (response.StatusCode, await response.CodeAsync()));
            Assert.InRange(int.Parse(response.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture), 1, 60);
        }
    }

    private static async Task<T> StartAsync<T>(T api)
        where T : ApiFactory
    {
        await api.InitializeAsync();
        return api;
    }

    private static async Task<string> AnswerAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return $"{(int)response.StatusCode} {string.Join(" ", body.RootElement.EnumerateObject().Where(p => p.Name != "traceId").Select(p => $"{p.Name}={p.Value}"))}";
    }

    /// <summary>Every row of every table, as text.</summary>
    private static async Task<string> DumpAsync(ApiFactory api)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = api.DbOf(DevSeed.BoreasId);
        await db.Database.OpenConnectionAsync(ct);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var tables = new List<string>();
        await using (var list = new NpgsqlCommand("SELECT quote_ident(tablename) FROM pg_tables WHERE schemaname = 'public'", connection))
        await using (var reader = await list.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                tables.Add(reader.GetString(0));
            }
        }

        Assert.Contains("event_log", tables);
        var dump = new StringBuilder();
        foreach (var table in tables)
        {
#pragma warning disable CA2100 // The names come from the database's own catalog, quoted by it.
            await using var rows = new NpgsqlCommand($"SELECT coalesce(string_agg(t::text, E'\\n'), '') FROM {table} t", connection);
#pragma warning restore CA2100
            dump.Append((string)(await rows.ExecuteScalarAsync(ct))!).Append('\n');
        }

        return dump.ToString();
    }

    private sealed class LoggingApi : ApiFactory
    {
        // Everything the application could ever log, not only what the default levels keep.
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["Logging:LogLevel:Default"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace",
        };

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddLogging(b => b.AddFakeLogging());
    }

    private sealed class LimitedApi : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["Auth:LoginPermitLimit"] = "3",
            ["Auth:LoginWindow"] = "00:01:00",
        };
    }
}
