namespace TaskFlow.Application.Abstractions;

public interface ITenantStatus
{
    ValueTask<bool> IsActiveAsync(Guid tenantId, CancellationToken cancellationToken = default);
}
