namespace TaskFlow.Domain.Common;

/// <summary>An entity owned by exactly one tenant: filtered by tenant on read and stamped/guarded on write.</summary>
public interface ITenantEntity
{
    Guid TenantId { get; }

    void SetTenant(Guid tenantId);
}
