using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Scorecard.Application.Identity;
using Scorecard.PublicQuotes;

namespace Scorecard.Api.Http;

/// <summary>
/// Sign-in attempts per client IP in a fixed window (spec 0002, R-6; docs/security.md). Answers
/// 429 with Retry-After before the handler runs, so the answer never depends on the e-mail.
/// Behind a reverse proxy the address comes from <see cref="ReverseProxy"/>.
/// </summary>
internal static class LoginRateLimit
{
    public const string Policy = "login";

    public static IServiceCollection AddLoginRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(Policy, http =>
            {
                var limits = http.RequestServices.GetRequiredService<LoginProtectionOptions>();
                return RateLimitPartition.GetFixedWindowLimiter(
                    ClientAddress.Partition(http.Connection.RemoteIpAddress),
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.LoginPermitLimit, Window = limits.LoginWindow, QueueLimit = 0 });
            });
            o.OnRejected = async (context, cancellationToken) =>
            {
                var http = context.HttpContext;
                var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? retryAfter
                    : http.RequestServices.GetRequiredService<LoginProtectionOptions>().LoginWindow;
                var seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
                http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                await Results.Problem(
                        "Çok fazla istek. Biraz bekleyip tekrar deneyin.",
                        statusCode: StatusCodes.Status429TooManyRequests,
                        extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = "rate_limited", ["retryAfter"] = seconds })
                    .ExecuteAsync(http).ConfigureAwait(false);
            };
        });
}
