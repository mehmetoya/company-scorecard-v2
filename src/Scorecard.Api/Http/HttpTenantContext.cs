using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.Http;

/// <summary>
/// Tenant comes from the validated access token (docs/security.md), never a header, route or body; or,
/// on the public endpoints, from the row a customer link's key belongs to (ADR 0002, spec 0009). A link
/// wins over a token and carries no user and no role, so no message that asks for a role runs with it.
/// </summary>
internal sealed class HttpTenantContext(IHttpContextAccessor accessor, LinkTenant link) : ITenantContext, ICallerSession
{
    public bool IsAuthenticated => SignedIn && TenantId != Guid.Empty;

    public Guid UserId => ReadGuid(ScorecardClaims.Subject);

    public Guid TenantId => link.TenantId ?? ReadGuid(ScorecardClaims.Tenant);

    public Role Role => SignedIn && Enum.TryParse<Role>(accessor.HttpContext?.User.FindFirst(ScorecardClaims.Role)?.Value, out var role) ? role : default;

    private bool SignedIn => link.TenantId is null && accessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    /// <summary>Null for a link's request: a key is no session (spec 0010, R-20).</summary>
    public string? SessionHash => SignedIn ? accessor.HttpContext!.User.FindFirst(ScorecardClaims.Session)?.Value : null;

    /// <summary>Null for a link's request, as above.</summary>
    public Guid? FamilyId => ReadGuid(ScorecardClaims.Family) is var family && family != Guid.Empty ? family : null;

    private Guid ReadGuid(string claim) =>
        SignedIn && Guid.TryParse(accessor.HttpContext!.User.FindFirst(claim)?.Value, out var id) ? id : Guid.Empty;
}
