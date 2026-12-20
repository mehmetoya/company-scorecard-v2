using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

/// <summary>The API against a fresh database with both demo tenants seeded and a fixed clock.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "test-parola-0001";

    private readonly string database = "t_" + Guid.NewGuid().ToString("N");

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var postgres = PostgresFixture.Current ?? throw new InvalidOperationException("PostgreSQL fixture not started.");
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(l => l.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning));
        builder.UseSetting("ConnectionStrings:Scorecard", postgres.ConnectionStringFor(database));
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-0001-at-least-32-bytes-long");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            ConfigureTestServices(services);
        });
    }

    public async ValueTask InitializeAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database.MigrateAsync();
        await DevSeed.RunAsync(scope.ServiceProvider.GetRequiredService<DbContextOptions<ScorecardDbContext>>(), scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(), Password, NullLogger.Instance);
    }

    public override async ValueTask DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>A client over https (the refresh cookie is Secure) that keeps cookies.</summary>
    public HttpClient CreateHttpsClient(bool handleCookies = true) =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = handleCookies });

    public async Task<HttpClient> SignedInClientAsync(string email)
    {
        var client = CreateHttpsClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<TokenBody>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    public sealed record TokenBody(string AccessToken, DateTimeOffset ExpiresAt);
}
