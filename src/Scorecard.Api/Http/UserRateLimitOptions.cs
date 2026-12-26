namespace Scorecard.Api.Http;

/// <summary>The internal API's limit per signed-in user (docs/security.md, B-33), over all its endpoints together.</summary>
public sealed class UserRateLimitOptions
{
    public const string Section = "Api";

    public int UserPermitLimit { get; set; } = 300;

    /// <summary>Previews and imports together: reading a workbook costs far more than a query (plan 0012, R-10).</summary>
    public int ImportPermitLimit { get; set; } = 20;

    public TimeSpan UserWindow { get; set; } = TimeSpan.FromMinutes(1);
}
