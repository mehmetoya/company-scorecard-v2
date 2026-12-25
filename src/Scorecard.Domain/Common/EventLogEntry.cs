namespace Scorecard.Domain.Common;

/// <summary>
/// One append-only event (BR-10, spec 0003 R-9): who changed what on which record, from what to
/// what, and when. No setter after construction; the database also refuses UPDATE and DELETE.
/// </summary>
public sealed class EventLogEntry : ITenantOwned
{
    /// <summary>The actor of an event nobody signed in for: a customer's link (spec 0009). Such an event carries the IP address.</summary>
    public static readonly Guid PublicActor = Guid.Empty;

    private EventLogEntry()
    {
        EntityType = string.Empty;
        EventType = string.Empty;
    }

    public EventLogEntry(Guid id, Guid tenantId, string entityType, Guid entityId, string eventType, string? before, string? after, Guid actorUserId, DateTimeOffset occurredAt, string? ipAddress = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        Id = id;
        TenantId = tenantId;
        EntityType = entityType;
        EntityId = entityId;
        EventType = eventType;
        Before = before;
        After = after;
        ActorUserId = actorUserId;
        OccurredAt = occurredAt;
        IpAddress = ipAddress;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string EntityType { get; private set; }

    public Guid EntityId { get; private set; }

    public string EventType { get; private set; }

    public string? Before { get; private set; }

    public string? After { get; private set; }

    public Guid ActorUserId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string? IpAddress { get; private set; }
}
