using System.Threading.RateLimiting;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Scorecard.Application.PublicQuotes;

namespace Scorecard.PublicQuotes;

/// <summary>
/// The product's only internet-facing surface (docs/architecture.md): two anonymous endpoints opened by
/// a link's key. It knows nothing of users, tokens or the internal API.
/// </summary>
public static class PublicQuotesModule
{
    private const string PerIp = "public-quote-ip";

    /// <summary>An approval is a number and a name. Anyone can post here, so the server's 30 MB default is refused.</summary>
    private const int MaxRequestBytes = 16 * 1024;

    /// <summary>Marks the module's own endpoints.</summary>
    private sealed record PublicQuoteEndpoint;

    private sealed record ApprovalBody(int? Revision, string? Name);

    public static IServiceCollection AddPublicQuotes(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<PublicQuoteOptions>()
            .Bind(configuration.GetSection(PublicQuoteOptions.Section))
            .Validate(
                o => o is { IpPermitLimit: > 0, KeyPermitLimit: > 0, ApprovalPermitLimit: > 0 }
                    && o.IpWindow > TimeSpan.Zero && o.KeyWindow > TimeSpan.Zero && o.ApprovalWindow > TimeSpan.Zero,
                "PublicQuotes limits and windows must be positive.")
            .ValidateOnStart();
        services.AddSingleton<IPublicQuoteLimits, PublicQuoteLimits>();
        services.AddSingleton<PublicQuoteAnomalies>();

        // The app's rate limiter answers the 429; this only adds the policy, which runs before any key is looked at.
        return services.Configure<RateLimiterOptions>(o => o.AddPolicy(PerIp, http =>
        {
            var limits = http.RequestServices.GetRequiredService<IOptions<PublicQuoteOptions>>().Value;
            var clock = http.RequestServices.GetRequiredService<TimeProvider>();
            return RateLimitPartition.Get<string>(ClientAddress.Partition(http.Connection.RemoteIpAddress), _ => new WindowLimiter(limits.IpPermitLimit, limits.IpWindow, clock));
        }));
    }

    /// <summary>Goes before the rate limiter, whose refusal never reaches the endpoint.</summary>
    public static IApplicationBuilder UsePublicQuoteAnomalies(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            await next(http).ConfigureAwait(false);
            if (http.GetEndpoint()?.Metadata.GetMetadata<PublicQuoteEndpoint>() is not null)
            {
                http.RequestServices.GetRequiredService<PublicQuoteAnomalies>().Observe(http);
            }
        });

    public static IEndpointConventionBuilder MapPublicQuotes(this IEndpointRouteBuilder app)
    {
        var quote = app.MapGroup("/public/quote").AllowAnonymous().RequireRateLimiting(PerIp)
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes), new PublicQuoteEndpoint());

        quote.MapGet("", async (HttpContext http, IMediator mediator, CancellationToken ct) =>
            PublicQuoteHttp.ToHttp(await mediator.Send(new OpenPublicQuoteQuery(PublicQuoteHttp.Key(http), PublicQuoteHttp.ClientIp(http)), ct).ConfigureAwait(false), http));

        quote.MapPost("/approval", async (ApprovalBody body, HttpContext http, IMediator mediator, CancellationToken ct) =>
            PublicQuoteHttp.ToHttp(
                await mediator.Send(new ApprovePublicQuoteCommand(PublicQuoteHttp.Key(http), body.Revision, body.Name, PublicQuoteHttp.ClientIp(http)), ct).ConfigureAwait(false), http));

        return quote;
    }
}
