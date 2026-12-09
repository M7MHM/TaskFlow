namespace TaskFlow.Application.Abstractions;

/// <summary>Sets the tenant of the current request once (TenantResolutionMiddleware, or a background scope).</summary>
public interface ITenantSetter
{
    void SetTenant(Guid tenantId);
}
