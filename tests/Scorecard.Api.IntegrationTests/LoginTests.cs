using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class LoginTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Login_ValidCredentials_ReturnsAccessTokenAndRefreshCookie()
    {
        var client = api.CreateHttpsClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = Seed.BoreasOwner, password = ApiFactory.Password }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("sk_refresh=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);

        var token = (await response.Content.ReadFromJsonAsync<ApiFactory.TokenBody>(TestContext.Current.CancellationToken))!;
        Assert.Equal(api.Clock.GetUtcNow().AddMinutes(15), token.ExpiresAt);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        using var me = JsonDocument.Parse(await client.GetStringAsync("/api/me", TestContext.Current.CancellationToken));
        Assert.Equal("Selim Boreas", me.RootElement.GetProperty("displayName").GetString());
        Assert.Equal("Owner", me.RootElement.GetProperty("role").GetString());
        Assert.Equal(Seed.BoreasName, me.RootElement.GetProperty("organizationName").GetString());
    }

    [Fact]
    public async Task Login_EmailDifferentCase_Succeeds()
    {
        var response = await api.CreateHttpsClient().PostAsJsonAsync("/api/auth/login", new { email = "  SELIM@Boreas.TEST ", password = ApiFactory.Password }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownEmailOrWrongPassword_ReturnsSameProblem()
    {
        var client = api.CreateHttpsClient();

        var unknown = await client.PostAsJsonAsync("/api/auth/login", new { email = "yok@boreas.test", password = ApiFactory.Password }, TestContext.Current.CancellationToken);
        var wrong = await client.PostAsJsonAsync("/api/auth/login", new { email = Seed.BoreasOwner, password = "yanlis-parola-1" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.False(unknown.Headers.Contains("Set-Cookie"));
        Assert.False(wrong.Headers.Contains("Set-Cookie"));
        using var a = JsonDocument.Parse(await unknown.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var b = JsonDocument.Parse(await wrong.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("E-posta veya parola hatalı.", a.RootElement.GetProperty("detail").GetString());
        Assert.Equal(a.RootElement.GetProperty("detail").GetString(), b.RootElement.GetProperty("detail").GetString());
        Assert.Equal(a.RootElement.GetProperty("code").GetString(), b.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Login_EmptyFields_Returns400()
    {
        var response = await api.CreateHttpsClient().PostAsJsonAsync("/api/auth/login", new { email = "", password = "" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
