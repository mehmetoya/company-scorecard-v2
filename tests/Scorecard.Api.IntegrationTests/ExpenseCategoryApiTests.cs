using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Domain.Expenses;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0008 AC-3 (R-3): the starting categories and the unique names.</summary>
[Trait("Category", "Integration")]
public sealed class ExpenseCategoryApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] Defaults = ["Personel", "Kira", "Pazarlama", "Yazılım", "Vergi ve SGK", "Diğer"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SameName_IsRefused_NamingTheExisting()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        Assert.Equal(Defaults, (await finance.CategoriesAsync()).Select(c => c.Name).Take(6));

        foreach (var name in new[] { " kira ", "KİRA", "Kira" })
        {
            var response = await finance.PostCategoryAsync(name);
            Assert.Equal((HttpStatusCode.Conflict, "category_exists"), (response.StatusCode, await response.CodeAsync()));
            Assert.Contains("Bu adla bir kategori zaten var: Kira.", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }

        var blank = await finance.PostCategoryAsync("  ");
        Assert.Equal((HttpStatusCode.BadRequest, "name"), (blank.StatusCode, Assert.Single(await blank.FieldErrorsAsync()).Key));
        Assert.Single(await finance.CategoriesAsync(), c => ExpenseCategory.KeyOf(c.Name) == "kira");
    }

    [Fact]
    public async Task SameName_InOtherOrganization_IsAdded()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyFinance);

        Assert.Equal(HttpStatusCode.Created, (await boreas.PostCategoryAsync("Yakıt")).StatusCode);
        Assert.DoesNotContain(await kuzey.CategoriesAsync(), c => c.Name == "Yakıt");
        Assert.Equal(HttpStatusCode.Created, (await kuzey.PostCategoryAsync(" YAKIT ")).StatusCode);

        Assert.Contains(await kuzey.CategoriesAsync(), c => c.Name == "YAKIT");
        Assert.Contains(await boreas.CategoriesAsync(), c => c.Name == "Yakıt");
    }

    [Fact]
    public async Task ParallelAdds_OneWins()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasOwner);
        var tabB = await api.SignedInClientAsync(Seed.BoreasFinance);

        for (var round = 0; round < 5; round++)
        {
            var name = $"Yarış {round}";
            var responses = await Task.WhenAll(tabA.PostCategoryAsync(name), tabB.PostCategoryAsync(name.ToUpperInvariant()));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.Created);
            Assert.Equal((HttpStatusCode.Conflict, "category_exists"), (loser.StatusCode, await loser.CodeAsync()));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Defaults_ExistForOrganizationsBeforeAndAfterMigration(bool byIdempotentScript)
    {
        // A database as it was before spec 0008, with an organization in it (plan 0008, R-1 and R-16:
        // the migration before ours is taken from the list, never named).
        var connectionString = PostgresFixture.Current!.ConnectionStringFor("m_" + Guid.NewGuid().ToString("N"));
        var options = new DbContextOptionsBuilder<ScorecardDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options;
        var (before, after) = (Guid.NewGuid(), Guid.NewGuid());
        await using var db = new ScorecardDbContext(options, new JobCalls.TestTenant(before));
        try
        {
            var migrations = db.Database.GetMigrations().ToList();
            var ours = migrations.FindIndex(m => m.EndsWith("_ExpensesAndCategories", StringComparison.Ordinal));
            await db.GetService<IMigrator>().MigrateAsync(migrations[ours - 1], cancellationToken: Ct);
            await AddOrganizationAsync(connectionString, before);

            if (byIdempotentScript)
            {
                // The script wraps each statement in PL/pgSQL, where a bare SELECT is an error (review round 1, I-1).
                await RunAsync(connectionString, db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent));
            }

            await db.Database.MigrateAsync(Ct);
            await AddOrganizationAsync(connectionString, after);

            foreach (var organization in new[] { before, after })
            {
                await using var own = new ScorecardDbContext(options, new JobCalls.TestTenant(organization));
                var categories = await own.ExpenseCategories.OrderBy(c => c.DefaultOrder).ToListAsync(Ct);
                Assert.Equal(Defaults, categories.Select(c => c.Name));
                Assert.All(categories, c => Assert.Equal((organization, ExpenseCategory.KeyOf(c.Name)), (c.TenantId, c.NameKey)));
            }
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private static async Task RunAsync(string connectionString, string script)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(script, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task AddOrganizationAsync(string connectionString, Guid id)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var insert = new NpgsqlCommand(
            "INSERT INTO organizations (id, tenant_id, name, currency_code, fiscal_year_start_month, time_zone_id) VALUES ($1, $1, 'Eski Kurum', 'TRY', 1, 'Europe/Istanbul')",
            connection)
        {
            Parameters = { new() { Value = id } },
        };
        Assert.Equal(1, await insert.ExecuteNonQueryAsync(Ct));
    }
}
