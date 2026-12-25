using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Common;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0009 AC-2, AC-8 (R-6, R-7): the key leaves no trace, and a dead key tells nothing.</summary>
[Trait("Category", "Integration")]
public sealed class PublicQuoteSecurityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UnknownExpiredRevokedMissing_AnswerTheSame()
    {
        await using var api = await StartAsync(new PublicApi());
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var expired = (await sales.NewLinkAsync((await sales.SentAsync(api, validDays: 60)).Id)).Key;
        api.Clock.Advance(TimeSpan.FromDays(21));
        sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var revokedQuote = await sales.SentAsync(api);
        var revoked = (await sales.NewLinkAsync(revokedQuote.Id)).Key;
        await sales.RevokeLinkAsync(revokedQuote.Id);
        var unknown = QuoteLinkKey.Create().Value;

        var answers = new List<string>();
        foreach (var key in new[] { expired, revoked, unknown, "not-a-key", null })
        {
            answers.Add(await AnswerAsync(await api.OpenAsync(key)));
            answers.Add(await AnswerAsync(await api.ApproveAsync(key)));
        }

        Assert.Single(answers.Distinct(StringComparer.Ordinal));
        Assert.Contains("Bağlantı geçersiz ya da süresi dolmuş", answers[0], StringComparison.Ordinal);

        // A missing name is refused before the key is looked at, so it tells nothing about the key either.
        foreach (var key in new[] { expired, unknown, null })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await api.ApproveAsync(key, 0, "")).StatusCode);
        }
    }

    [Fact]
    public async Task Key_IsNowhereInLogsTracesOrDatabase()
    {
        var spans = new ConcurrentBag<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => spans.Add($"{a.OperationName} {a.DisplayName} {string.Join(' ', a.TagObjects.Select(t => $"{t.Key}={t.Value}"))} {string.Join(' ', a.Events.SelectMany(e => e.Tags).Select(t => $"{t.Key}={t.Value}"))}"),
        };
        ActivitySource.AddActivityListener(listener);
        await using var api = await StartAsync(new RecordingApi());
        var keys = new List<string>();

        // Success, conflict, not found, too many requests and a failure: every way the key can travel.
        foreach (var (key, status) in await EveryAnswerAsync(api))
        {
            keys.Add(key);
            Assert.NotEqual(0, (int)status.StatusCode);
        }

        keys = [.. keys.Distinct(StringComparer.Ordinal)];
        var logs = api.Services.GetFakeLogCollector().GetSnapshot()
            .Select(r => $"{r.Category} {r.Message} {r.Exception} {string.Join(' ', r.StructuredState?.Select(p => $"{p.Key}={p.Value}") ?? [])} {string.Join(' ', r.Scopes)}")
            .ToList();
        var database = await DumpAsync(api);

        // The nets hold something: the request was logged and traced, and the hash is in the database.
        Assert.Contains(logs, l => l.Contains("/public/quote", StringComparison.Ordinal));
        Assert.Contains(spans, s => s.Contains("HttpRequestIn", StringComparison.Ordinal));
        Assert.Contains(spans, s => s.Contains("ApprovePublicQuoteCommand", StringComparison.Ordinal));
        Assert.Contains(QuoteLinkKey.Parse(keys[0])!.Hash, database, StringComparison.Ordinal);
        foreach (var key in keys)
        {
            Assert.DoesNotContain(logs, l => l.Contains(key, StringComparison.Ordinal));
            Assert.DoesNotContain(spans, s => s.Contains(key, StringComparison.Ordinal));
            Assert.DoesNotContain(key, database, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task EveryAnswer_HasNoReferrerAndNoStore()
    {
        await using var api = await StartAsync(new RecordingApi());

        var answers = await EveryAnswerAsync(api);

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.NotFound, HttpStatusCode.Conflict, HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError],
            answers.Select(a => a.Response.StatusCode).Distinct().Order());
        Assert.All(answers, a =>
        {
            Assert.Equal("no-referrer", a.Response.Headers.GetValues("Referrer-Policy").Single());
            Assert.Equal("no-store", a.Response.Headers.GetValues("Cache-Control").Single());
            Assert.Equal("nosniff", a.Response.Headers.GetValues("X-Content-Type-Options").Single());
        });
    }

    [Fact]
    public async Task KeyInUrlOrBody_IsIgnored()
    {
        await using var api = await StartAsync(new PublicApi());
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var key = (await sales.NewLinkAsync((await sales.SentAsync(api)).Id)).Key;
        var client = api.CreateHttpsClient();

        var query = await client.GetAsync(new Uri($"/public/quote?key={key}&token={key}", UriKind.Relative), Ct);
        var route = await client.GetAsync(new Uri($"/public/quote/{key}", UriKind.Relative), Ct);
        var body = await client.PostAsJsonAsync("/public/quote/approval", new { key, token = key, revision = 0, name = "Deniz" }, Ct);

        Assert.All([query, route, body], r => Assert.False(r.IsSuccessStatusCode));
        Assert.Equal(HttpStatusCode.OK, (await api.OpenAsync(key)).StatusCode);
    }

    [Fact]
    public async Task EveryPublicEndpoint_LimitsTheRequestTo16Kb()
    {
        await using var api = await StartAsync(new PublicApi());

        var endpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/public", StringComparison.Ordinal)).ToList();

        Assert.Equal(2, endpoints.Count);
        Assert.All(endpoints, e => Assert.Equal(16 * 1024, e.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize));
    }

    /// <summary>The test server ignores the limit, so this one runs on Kestrel, as production does.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TooLargeBody_Is413_AndTellsNothing(bool chunked)
    {
        await using var api = new PublicApi();
        api.UseKestrel(0);
        await api.InitializeAsync();
        using var client = api.CreateClient();
        var key = QuoteLinkKey.Create().Value;

        var fits = await SendAsync(client, key, 15 * 1024, chunked);
        var tooLarge = await SendAsync(client, key, 17 * 1024, chunked);

        // The smaller body is read to its end: its name is too long.
        Assert.Equal(["name"], (await fits.FieldErrorsAsync()).Keys);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
        Assert.Equal("no-referrer", tooLarge.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("no-store", tooLarge.Headers.GetValues("Cache-Control").Single());
        Assert.Equal("nosniff", tooLarge.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("default-src 'none'; frame-ancestors 'none'", tooLarge.Headers.GetValues("Content-Security-Policy").Single());
        using var body = JsonDocument.Parse(await tooLarge.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["status", "title", "traceId", "type"], body.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(key, body.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"revision\": ")]
    [InlineData("{\"revision\": \"sıfır\", \"name\": \"Deniz\"}")]
    [InlineData("null")]
    [InlineData("")]
    public async Task UnreadableBody_Is400_AndTellsNothing(string json)
    {
        await using var api = await StartAsync(new PublicApi());
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var valid = (await sales.NewLinkAsync((await sales.SentAsync(api)).Id)).Key;
        var client = api.CreateHttpsClient(handleCookies: false);

        // A valid and an unknown key get the same answer: the body fails before the key is looked at.
        var answers = new List<string>();
        foreach (var key in new[] { valid, QuoteLinkKey.Create().Value })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/public/quote/approval");
            request.Headers.Authorization = new AuthenticationHeaderValue("QuoteKey", key);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await client.SendAsync(request, Ct);

            Assert.Equal((HttpStatusCode.BadRequest, "bad_request"), (response.StatusCode, await response.CodeAsync()));
            Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
            Assert.Equal("no-store", response.Headers.GetValues("Cache-Control").Single());
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
            Assert.Equal(["code", "status", "title", "traceId", "type"], body.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            answers.Add(await AnswerAsync(response));
        }

        Assert.Single(answers.Distinct(StringComparer.Ordinal));
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string key, int size, bool chunked)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/public/quote/approval");
        request.Headers.Authorization = new AuthenticationHeaderValue("QuoteKey", key);
        request.Headers.TransferEncodingChunked = chunked;
        const string Start = "{\"revision\":0,\"name\":\"";
        request.Content = new StringContent($"{Start}{new string('a', size - Start.Length - 2)}\"}}", Encoding.UTF8, "application/json");
        return await client.SendAsync(request, Ct);
    }

    /// <summary>One request per outcome, with the key each one carried.</summary>
    private static async Task<List<(string Key, HttpResponseMessage Response)>> EveryAnswerAsync(RecordingApi api)
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var key = (await sales.NewLinkAsync((await sales.SentAsync(api)).Id)).Key;
        var failing = (await sales.NewLinkAsync((await sales.SentAsync(api, RecordingApi.FailingAmount)).Id)).Key;
        var unknown = QuoteLinkKey.Create().Value;
        List<(string, HttpResponseMessage)> answers =
        [
            (key, await api.OpenAsync(key)),
            (key, await api.ApproveAsync(key, 9)),
            (unknown, await api.OpenAsync(unknown)),
            (failing, await api.ApproveAsync(failing)),
            (key, await api.ApproveAsync(key)),
        ];
        for (var i = 0; i <= RecordingApi.PerKey; i++)
        {
            answers.Add((failing, await api.OpenAsync(failing)));
        }

        return answers;
    }

    private static async Task<string> AnswerAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var fields = body.RootElement.EnumerateObject().Where(p => p.Name != "traceId").Select(p => $"{p.Name}={p.Value}");
        var headers = response.Headers.Concat(response.Content.Headers).Where(h => h.Key is not "Content-Length" and not "Date").Select(h => $"{h.Key}={string.Join(',', h.Value)}").Order(StringComparer.Ordinal);
        return string.Join('\n', [((int)response.StatusCode).ToString(CultureInfo.InvariantCulture), .. fields, .. headers]);
    }

    /// <summary>Every row of every table as text.</summary>
    private static async Task<string> DumpAsync(ApiFactory api)
    {
        await using var db = api.Db(DevSeed.BoreasId);
        await using var connection = new NpgsqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(Ct);
        var tables = new List<string>();
        await using (var list = new NpgsqlCommand("SELECT quote_ident(table_name) FROM information_schema.tables WHERE table_schema = 'public'", connection))
        await using (var reader = await list.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var dump = new List<string>();
        foreach (var table in tables)
        {
            await using var rows = new NpgsqlCommand($"SELECT coalesce(string_agg(t::text, ' '), '') FROM {table} t", connection);
            dump.Add((string)(await rows.ExecuteScalarAsync(Ct))!);
        }

        return string.Join('\n', dump);
    }

    private static async Task<T> StartAsync<T>(T api)
        where T : ApiFactory
    {
        await api.InitializeAsync();
        return api;
    }

    /// <summary>Logs everything at Trace, limits a key to a few requests, and fails for one amount.</summary>
    private sealed class RecordingApi : PublicApi
    {
        public const string FailingAmount = "666";
        public const int PerKey = 4;

        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["PublicQuotes:IpPermitLimit"] = "100000",
            ["PublicQuotes:KeyPermitLimit"] = PerKey.ToString(CultureInfo.InvariantCulture),
        };

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.AddLogging(b => b.AddFakeLogging().AddFilter<FakeLoggerProvider>(null, LogLevel.Trace));
            var real = services.Last(d => d.ServiceType == typeof(IWonQuoteJobs)).ImplementationType!;
            services.RemoveAll<IWonQuoteJobs>();
            services.AddScoped<IWonQuoteJobs>(sp => new FailForOne((IWonQuoteJobs)ActivatorUtilities.CreateInstance(sp, real)));
        }

        private sealed class FailForOne(IWonQuoteJobs jobs) : IWonQuoteJobs
        {
            public Task<AppError?> AddAsync(Quote quote, RevenuePlanInput? plan, Guid actorUserId, OrganizationNow now, CancellationToken cancellationToken) =>
                quote.WonAmount!.Value.Amount == 666m
                    ? throw new InvalidOperationException("Broken on purpose.")
                    : jobs.AddAsync(quote, plan, actorUserId, now, cancellationToken);
        }
    }
}
