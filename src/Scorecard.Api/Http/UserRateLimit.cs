using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Api.Http;

/// <summary>
/// Requests per signed-in user, whatever the session or the endpoint. The answer to a request over
/// the limit is LoginRateLimit's. Anonymous endpoints have limits of their own or, like renewing and
/// signing out, none: a busy page must not end the session (B-18).
/// </summary>
internal static class UserRateLimit
{
    public static IServiceCollection AddUserRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<UserRateLimitOptions>()
            .Bind(configuration.GetSection(UserRateLimitOptions.Section))
            .Validate(o => o.UserPermitLimit > 0 && o.UserWindow > TimeSpan.Zero, "Api limit and window must be positive.")
            .ValidateOnStart();
        return services.Configure<RateLimiterOptions>(o => o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
        {
            var user = http.User.FindFirst(ScorecardClaims.Subject)?.Value;
            if (user is null || http.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            {
                return RateLimitPartition.GetNoLimiter(string.Empty);
            }

            var limits = http.RequestServices.GetRequiredService<IOptions<UserRateLimitOptions>>().Value;
            return RateLimitPartition.GetFixedWindowLimiter(
                user, _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.UserPermitLimit, Window = limits.UserWindow, QueueLimit = 0 });
        }));
    }
}
