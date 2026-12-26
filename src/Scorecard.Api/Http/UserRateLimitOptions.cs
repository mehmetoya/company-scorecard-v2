namespace Scorecard.Api.Http;

/// <summary>The internal API's limit per signed-in user (docs/security.md, B-33), over all its endpoints together.</summary>
public sealed class UserRateLimitOptions
{
    public const string Section = "Api";

    public int UserPermitLimit { get; set; } = 300;

    public TimeSpan UserWindow { get; set; } = TimeSpan.FromMinutes(1);
}
