using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Scorecard.Api.IntegrationTests.Infrastructure.PostgresFixture))]

namespace Scorecard.Api.IntegrationTests.Infrastructure;

/// <summary>
/// One PostgreSQL container per test run; each test class gets its own fresh database
/// (docs/testing.md, Resource hygiene 5). The container is stopped at the end of the run.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public static PostgresFixture? Current { get; private set; }

    public string ConnectionStringFor(string database) =>
        new Npgsql.NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Database = database }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        Current = this;
    }

    public async ValueTask DisposeAsync() => await container.DisposeAsync();
}
