namespace TaskFlow.Application.Abstractions;

public interface ITenantProvider
{
    Guid TenantId { get; }

    bool HasTenant { get; }
}
