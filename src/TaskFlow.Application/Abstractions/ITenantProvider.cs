namespace TaskFlow.Application.Abstractions;

/// <summary>The tenant of the current request, as resolved from the validated access token.</summary>
public interface ITenantProvider
{
    /// <summary>The current tenant. Throws when none has been resolved: tenant data never falls back to "all tenants".</summary>
    Guid TenantId { get; }

    bool HasTenant { get; }
}
