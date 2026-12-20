using Mediator;
using Microsoft.Extensions.Options;
using Scorecard.Api.Http;
using Scorecard.Application.Identity;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Api.Endpoints;

internal static class AuthEndpoints
{
    public const string RefreshCookie = "sk_refresh";
    private const string CookiePath = "/api/auth";

    public sealed record LoginRequest(string Email, string Password);

    public sealed record AccessTokenResponse(string AccessToken, DateTimeOffset ExpiresAt);

    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").AllowAnonymous().WithTenancy(Tenancy.Anonymous);

        auth.MapPost("/login", async (LoginRequest body, IMediator mediator, HttpContext http, CancellationToken ct) =>
        {
            var result = await mediator.Send(new LoginCommand(body.Email ?? string.Empty, body.Password ?? string.Empty), ct);
            return result.ToHttp(r =>
            {
                SetRefreshCookie(http, r.RefreshToken);
                return Results.Ok(new AccessTokenResponse(r.AccessToken.Value, r.AccessToken.ExpiresAt));
            });
        }).RequireRateLimiting(LoginRateLimit.Policy);

        auth.MapPost("/refresh", async (IMediator mediator, HttpContext http, CancellationToken ct) =>
        {
            var result = await mediator.Send(new RefreshCommand(http.Request.Cookies[RefreshCookie]), ct);
            if (!result.IsSuccess)
            {
                ClearRefreshCookie(http);
            }

            return result.ToHttp(r =>
            {
                // Rotation (spec 0002, R-1): every refresh writes the next token of the chain.
                SetRefreshCookie(http, r.RefreshToken);
                return Results.Ok(new AccessTokenResponse(r.AccessToken.Value, r.AccessToken.ExpiresAt));
            });
        });

        auth.MapPost("/logout", async (IMediator mediator, HttpContext http, CancellationToken ct) =>
        {
            await mediator.Send(new LogoutCommand(http.Request.Cookies[RefreshCookie]), ct);
            ClearRefreshCookie(http);
            return Results.NoContent();
        });
    }

    private static void SetRefreshCookie(HttpContext http, IssuedToken token) =>
        http.Response.Cookies.Append(RefreshCookie, token.Value, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = token.ExpiresAt,
        });

    private static void ClearRefreshCookie(HttpContext http) =>
        http.Response.Cookies.Delete(RefreshCookie, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = CookiePath });
}
