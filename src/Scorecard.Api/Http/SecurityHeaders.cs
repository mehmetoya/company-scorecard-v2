namespace Scorecard.Api.Http;

/// <summary>
/// docs/security.md, Input &amp; output: an API response is never framed, sniffed, cached or given a
/// referrer. Written as the response starts, because the exception handler clears headers set earlier
/// and a 500 needs them too (spec 0009, AC-8).
/// </summary>
internal static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cache-Control"] = "no-store";
            return Task.CompletedTask;
        });
        await next(context).ConfigureAwait(false);
    });
}
