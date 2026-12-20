using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

/// <summary>Sign-in and refresh with the refresh cookie handled by hand, so a test can replay old values.</summary>
internal static class AuthCalls
{
    public static async Task<HttpResponseMessage> LoginAsync(this ApiFactory api, string email, string password)
    {
        var client = api.CreateHttpsClient(handleCookies: false);
        return await client.PostAsJsonAsync("/api/auth/login", new { email, password }, TestContext.Current.CancellationToken);
    }

    /// <summary>The "sk_refresh=…" pair of a successful sign-in.</summary>
    public static async Task<string> SignInCookieAsync(this ApiFactory api, string email)
    {
        var response = await api.LoginAsync(email, ApiFactory.Password);
        response.EnsureSuccessStatusCode();
        return RefreshCookie(response) ?? throw new InvalidOperationException("No refresh cookie.");
    }

    public static async Task<(HttpStatusCode Status, string? Cookie)> RefreshAsync(this ApiFactory api, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", cookie);
        var response = await api.CreateHttpsClient(handleCookies: false).SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, response.IsSuccessStatusCode ? RefreshCookie(response) : null);
    }

    public static async Task<string?> CodeAsync(this HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return body.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static string? RefreshCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(c => c.StartsWith("sk_refresh=", StringComparison.Ordinal) && !c.StartsWith("sk_refresh=;", StringComparison.Ordinal))?.Split(';')[0]
            : null;
}
