using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Api.Http;

/// <summary>Tenant comes from the validated access token only (docs/security.md): never a header, route or body.</summary>
internal sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext, ICallerSession
{
    public bool IsAuthenticated => accessor.HttpContext?.User.Identity?.IsAuthenticated == true && TenantId != Guid.Empty;

    public Guid UserId => ReadGuid(ScorecardClaims.Subject);

    public Guid TenantId => ReadGuid(ScorecardClaims.Tenant);

    public Role Role => Enum.TryParse<Role>(accessor.HttpContext?.User.FindFirst(ScorecardClaims.Role)?.Value, out var role) ? role : default;

    public string? SessionHash => accessor.HttpContext?.User.FindFirst(ScorecardClaims.Session)?.Value;

    private Guid ReadGuid(string claim) =>
        accessor.HttpContext?.User.Identity?.IsAuthenticated == true
        && Guid.TryParse(accessor.HttpContext.User.FindFirst(claim)?.Value, out var id) ? id : Guid.Empty;
}
