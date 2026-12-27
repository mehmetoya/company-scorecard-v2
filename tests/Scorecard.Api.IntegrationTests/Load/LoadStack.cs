using System.Security.Cryptography;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.PostgreSql;

namespace Scorecard.Api.IntegrationTests.Load;

/// <summary>How k6 ended and what it printed: the numbers on stdout, its log on stderr.</summary>
internal sealed record K6Run(long ExitCode, string Numbers, string Log);

/// <summary>
/// The load test's own network with PostgreSQL, the API as the build step left it and k6 (spec 0017, R-9).
/// Nothing is read from the developer's .env or database. Testcontainers' reaper removes all of it when
/// the test process is killed (plan R-8).
/// </summary>
internal sealed class LoadStack : IAsyncDisposable
{
    private const string DatabaseHost = "db";
    private const string ApiHost = "api";
    private const int DatabasePort = 5432;
    private const int ApiPort = 8080;
    private const string ScriptPath = "/load/month-end.js";
    private const int LogLines = 40;

    private readonly string databasePassword = NewSecret();
    private readonly string signingKey = NewSecret();
    private readonly INetwork network;
    private readonly PostgreSqlContainer database;
    private readonly IContainer api;
    private IContainer? k6;

    public LoadStack()
    {
        network = new NetworkBuilder().WithLogger(NullLogger.Instance).Build();
        database = new PostgreSqlBuilder("postgres:18-alpine")
            .WithLogger(NullLogger.Instance)
            .WithNetwork(network)
            .WithNetworkAliases(DatabaseHost)
            .WithPassword(databasePassword)
            .Build();

        // The product's own settings, and no other: its limits stay the defaults (R-8). Every request
        // comes from k6's container, so Docker's private networks are the trusted proxy (plan R-1).
        ApiEnvironment = new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Production",
            ["ConnectionStrings__Scorecard"] = $"Host={DatabaseHost};Port={DatabasePort};Database={PostgreSqlBuilder.DefaultDatabase};Username={PostgreSqlBuilder.DefaultUsername};Password={databasePassword}",
            ["Jwt__SigningKey"] = signingKey,
            ["ReverseProxy__TrustedProxies__0"] = "10.0.0.0/8",
            ["ReverseProxy__TrustedProxies__1"] = "172.16.0.0/12",
            ["ReverseProxy__TrustedProxies__2"] = "192.168.0.0/16",
        };
        api = new ContainerBuilder("mcr.microsoft.com/dotnet/aspnet:10.0")
            .WithLogger(NullLogger.Instance)
            .WithNetwork(network)
            .WithNetworkAliases(ApiHost)
            .WithBindMount(Built("src", "Scorecard.Api", "bin", "Release", "net10.0"), "/app", AccessMode.ReadOnly)
            .WithWorkingDirectory("/app")
            .WithCommand("dotnet", "Scorecard.Api.dll")
            .WithEnvironment(ApiEnvironment)
            .WithPortBinding(ApiPort, assignRandomHostPort: true)

            // An endpoint that needs a session and counts in no limit.
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
                r => r.ForPort(ApiPort).ForPath("/api/me").ForStatusCode(System.Net.HttpStatusCode.Unauthorized), w => w.WithTimeout(TimeSpan.FromSeconds(60))))
            .Build();
    }

    public IReadOnlyDictionary<string, string> ApiEnvironment { get; }

    /// <summary>The password of all the run's users.</summary>
    public string UserPassword { get; } = NewSecret();

    /// <summary>What no output may show.</summary>
    public IReadOnlyList<string> Secrets => [databasePassword, signingKey, UserPassword];

    /// <summary>The database as the test reaches it from outside the network.</summary>
    public string ConnectionString => database.GetConnectionString();

    public async Task StartDatabaseAsync(CancellationToken cancellationToken)
    {
        await network.CreateAsync(cancellationToken);
        await database.StartAsync(cancellationToken);
    }

    public Task StartApiAsync(CancellationToken cancellationToken) => api.StartAsync(cancellationToken);

    /// <summary>Runs the month end to its end. The secrets go in as environment variables, never as arguments or files.</summary>
    public async Task<K6Run> RunK6Async(LoadData data, CancellationToken cancellationToken)
    {
        // LOAD_: k6 reads its own options from bare names too (COLLECTORS is one).
        k6 = new ContainerBuilder("grafana/k6:2.4.0")
            .WithLogger(NullLogger.Instance)
            .WithNetwork(network)
            .WithResourceMapping(await File.ReadAllBytesAsync(Built("tests", "load", "month-end.js"), cancellationToken), FilePath.Of(ScriptPath))
            .WithEnvironment("LOAD_BASE_URL", $"http://{ApiHost}:{ApiPort}")
            .WithEnvironment("LOAD_PASSWORD", UserPassword)
            .WithEnvironment("LOAD_USERS", JsonSerializer.Serialize(data.Users.Select(u => new { u.Email, Role = u.Role.ToString(), u.Share, u.Address }), JsonSerializerOptions.Web))
            .WithEnvironment("LOAD_PUBLIC_QUOTES", JsonSerializer.Serialize(data.PublicQuotes.Take(2), JsonSerializerOptions.Web))
            .WithEnvironment("LOAD_COLLECTORS", LoadData.Collectors.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .WithEnvironment("LOAD_QUOTES", LoadData.Expected.Quotes.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .WithEnvironment("LOAD_OPEN_QUOTES", LoadData.Expected.OpenQuotes.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .WithCommand("run", "--quiet", "--no-color", "--no-usage-report", ScriptPath)
            .Build();
        await k6.StartAsync(cancellationToken);
        var exitCode = await k6.GetExitCodeAsync(cancellationToken);
        var (numbers, log) = await k6.GetLogsAsync(timestampsEnabled: false, ct: cancellationToken);
        return new K6Run(exitCode, numbers, log);
    }

    /// <summary>The API's log from its first error on; empty when it has none or never ran.</summary>
    public async Task<string> ApiErrorsAsync(CancellationToken cancellationToken)
    {
        if (api.State == TestcontainersStates.Undefined)
        {
            return string.Empty;
        }

        var (log, errors) = await api.GetLogsAsync(timestampsEnabled: false, ct: cancellationToken);
        string[] starts = ["fail:", "crit:", "Unhandled exception"];
        var lines = (log + '\n' + errors).Split('\n');
        return string.Join('\n', lines.SkipWhile(l => !starts.Any(s => l.StartsWith(s, StringComparison.Ordinal))).Take(LogLines));
    }

    public async ValueTask DisposeAsync()
    {
        if (k6 is not null)
        {
            await k6.DisposeAsync();
        }

        await api.DisposeAsync();
        await database.DisposeAsync();
        await network.DisposeAsync();
    }

    private static string NewSecret() => RandomNumberGenerator.GetHexString(48, lowercase: true);

    /// <summary>A path under the repository's root, which holds the solution file.</summary>
    private static string Built(params string[] parts)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Scorecard.slnx")))
        {
            root = root.Parent;
        }

        var path = Path.Combine([root?.FullName ?? throw new InvalidOperationException("Scorecard.slnx not found above the tests."), .. parts]);
        return Path.Exists(path) ? path : throw new InvalidOperationException($"{path} is missing: build the solution in Release first.");
    }
}
