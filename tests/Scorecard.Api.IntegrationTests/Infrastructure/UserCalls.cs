using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

internal sealed record UserDto(Guid Id, string DisplayName, string Email, string Role, string Status, DateTimeOffset? LinkExpiresAt, bool LinkExpired);

internal sealed record UserLinkDto(UserDto User, string Key, DateTimeOffset ExpiresAt);

internal sealed record LinkViewDto(string Purpose, string Email, string OrganizationName, string InvitedBy, string Role);

/// <summary>User management calls for the spec 0010 suites.</summary>
internal static class UserCalls
{
    public const string NewPassword = "yeni-parola-0002";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<IReadOnlyList<UserDto>> UsersAsync(this HttpClient client) =>
        (await client.GetFromJsonAsync<List<UserDto>>("/api/users", QuoteCalls.Json, Ct))!;

    public static async Task<UserDto> UserAsync(this HttpClient client, string email) =>
        (await client.UsersAsync()).Single(u => u.Email == email);

    public static Task<HttpResponseMessage> PostInviteAsync(this HttpClient client, string? email, string? role = "Finance", string? displayName = "Lale Çınar") =>
        client.PostAsJsonAsync("/api/users", new { displayName, email, role }, Ct);

    public static async Task<UserLinkDto> InviteAsync(this HttpClient client, string email, string role = "Finance") =>
        await (await client.PostInviteAsync(email, role)).ReadLinkAsync();

    public static Task<HttpResponseMessage> PostUserAsync(this HttpClient client, Guid id, string action) =>
        client.PostAsync(new Uri($"/api/users/{id}/{action}", UriKind.Relative), null, Ct);

    public static Task<HttpResponseMessage> PutRoleAsync(this HttpClient client, Guid id, string? role) =>
        client.PutAsJsonAsync($"/api/users/{id}/role", new { role }, Ct);

    public static async Task<UserLinkDto> ReadLinkAsync(this HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        }

        return (await response.Content.ReadFromJsonAsync<UserLinkDto>(QuoteCalls.Json, Ct))!;
    }

    /// <summary>Anonymous, like the page behind the link.</summary>
    public static Task<HttpResponseMessage> OpenLinkAsync(this ApiFactory api, string? key) =>
        api.CreateHttpsClient(handleCookies: false).PostAsJsonAsync("/api/auth/link", new { key }, Ct);

    public static Task<HttpResponseMessage> SetPasswordAsync(this ApiFactory api, string? key, string? password = NewPassword) =>
        api.CreateHttpsClient(handleCookies: false).PostAsJsonAsync("/api/auth/password", new { key, password }, Ct);

    /// <summary>An active user made the way a real one is: invited, then a password chosen through the link.</summary>
    public static async Task<UserDto> ActiveUserAsync(this ApiFactory api, HttpClient owner, string email, string role)
    {
        var invitation = await owner.InviteAsync(email, role);
        (await api.SetPasswordAsync(invitation.Key)).EnsureSuccessStatusCode();
        return await owner.UserAsync(email);
    }

    public static async Task<HttpClient> SignedInWithAsync(this ApiFactory api, string email, string password)
    {
        var response = await api.LoginAsync(email, password);
        response.EnsureSuccessStatusCode();
        var client = api.CreateHttpsClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await response.Content.ReadFromJsonAsync<ApiFactory.TokenBody>(Ct))!.AccessToken);
        return client;
    }

    /// <summary>The database as one tenant sees it.</summary>
    public static ScorecardDbContext DbOf(this ApiFactory api, Guid tenantId) =>
        new(api.Services.GetRequiredService<IServiceScopeFactory>().CreateScope().ServiceProvider.GetRequiredService<DbContextOptions<ScorecardDbContext>>(), new TenantOf(tenantId));

    private sealed class TenantOf(Guid tenantId) : ITenantContext
    {
        public bool IsAuthenticated => true;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => tenantId;

        public Role Role => Role.Owner;
    }
}
