namespace TaskFlow.Domain.Common;

public interface ITenantEntity
{
    Guid TenantId { get; }

    void SetTenant(Guid tenantId);
}
