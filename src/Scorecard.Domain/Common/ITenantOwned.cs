namespace Scorecard.Domain.Common;

/// <summary>Every tenant-owned entity carries its tenant; the persistence filter relies on it (ADR 0002).</summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
