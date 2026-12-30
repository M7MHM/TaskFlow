namespace TaskFlow.Application.Abstractions;

public interface ITenantSetter
{
    void SetTenant(Guid tenantId);
}
