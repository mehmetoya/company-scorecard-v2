using Microsoft.Extensions.Logging;
using Scorecard.Application.Identity;

namespace Scorecard.Infrastructure.Identity;

/// <summary>Security events go to the application log (and from there to tracing); never shown on screen.</summary>
internal sealed partial class SecurityEventLog(ILogger<SecurityEventLog> logger, TimeProvider clock) : ISecurityEvents
{
    public void Record(SecurityEventKind kind, Guid? tenantId, Guid? userId) =>
        Log(logger, kind, tenantId, userId, clock.GetUtcNow());

    [LoggerMessage(EventId = 4000, EventName = "SecurityEvent", Level = LogLevel.Warning,
        Message = "Security event {Kind}: tenant {TenantId}, user {UserId}, at {At}")]
    private static partial void Log(ILogger logger, SecurityEventKind kind, Guid? tenantId, Guid? userId, DateTimeOffset at);
}
