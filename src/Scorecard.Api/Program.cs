using System.Diagnostics;
using System.Text.Json.Serialization;
using FluentValidation;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scorecard.Api.Endpoints;
using Scorecard.Api.Http;
using Scorecard.Api.Jobs;
using Scorecard.Application.Behaviors;
using Scorecard.Application.Common;
using Scorecard.Application.Scorecard;
using Scorecard.Infrastructure;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;
using Scorecard.PublicQuotes;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddScoped<ICallerSession, HttpTenantContext>();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddValidatorsFromAssemblyContaining<GetScorecardQuery>();
builder.Services.AddMediator((MediatorOptions options) =>
{
    options.Assemblies = [typeof(GetScorecardQuery)];
    options.ServiceLifetime = ServiceLifetime.Scoped;
    // Order is the brief's (§8): validation → RBAC → tenant context → telemetry.
    options.PipelineBehaviors =
    [
        typeof(ValidationBehavior<,>),
        typeof(AuthorizationBehavior<,>),
        typeof(TenantContextBehavior<,>),
        typeof(TelemetryBehavior<,>),
    ];
});

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new MoneyJsonConverter());
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>, TimeProvider>((o, jwt, clock) =>
    {
        o.MapInboundClaims = false;
        o.TimeProvider = clock;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Value.Issuer,
            ValidAudience = jwt.Value.Audience,
            IssuerSigningKey = AccessTokenIssuer.SigningKey(jwt.Value),
            ClockSkew = TimeSpan.Zero,
            // Lifetime is checked against the injected clock, not the wall clock (docs/conventions.md, Time).
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                var now = clock.GetUtcNow().UtcDateTime;
                return (notBefore is null || notBefore <= now) && expires is not null && now < expires;
            },
            NameClaimType = ScorecardClaims.Subject,
            RoleClaimType = ScorecardClaims.Role,
        };
    });
// docs/security.md: default deny. An endpoint without its own policy still needs a signed-in user;
// only /api/auth/* and the public module (/public/*, opened by a link's key) opt out with AllowAnonymous.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
{
    // The support code users see (spec 0001, R-12): the full trace id, nothing internal.
    c.ProblemDetails.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? c.HttpContext.TraceIdentifier;

    // A request that could not be read (broken JSON, malformed id) never reaches a handler, so it has
    // no code of its own (spec 0011, R-6). Field errors keep their shape: errors, no code.
    if (c.ProblemDetails is { Status: StatusCodes.Status400BadRequest } and not HttpValidationProblemDetails)
    {
        c.ProblemDetails.Extensions.TryAdd("code", "bad_request");
    }
});

// Off in every environment: Development would otherwise throw and answer 500 (B-21).
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);

builder.Services.AddReverseProxy(builder.Configuration);
builder.Services.AddLoginRateLimit();
builder.Services.AddUserRateLimit(builder.Configuration);
builder.Services.AddHostedService<IdentityCleanupJob>();
builder.Services.AddPublicQuotes(builder.Configuration);

var app = builder.Build();

// First: everything after it sees the client's address, not the proxy's.
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseSecurityHeaders();
app.UseAuthentication();
app.UseAuthorization();
app.UsePublicQuoteAnomalies();
app.UseRateLimiter();

app.MapAuth();
app.MapMe();
app.MapScorecard();
app.MapCustomers();
app.MapQuotes();
app.MapJobs();
app.MapCollections();
app.MapTargets();
app.MapExpenses();
app.MapImports();
app.MapUsers();
app.MapPublicQuotes().WithTenancy(Tenancy.PublicLink);

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database.MigrateAsync();
    await DevSeed.RunAsync(scope.ServiceProvider.GetRequiredService<DbContextOptions<ScorecardDbContext>>(), scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>(), app.Configuration["Seed:Password"], app.Logger);
}

await app.RunAsync();

public partial class Program;
