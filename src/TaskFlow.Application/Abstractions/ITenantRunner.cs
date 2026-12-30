namespace TaskFlow.Application.Abstractions;

public interface ITenantRunner
{
    Task RunAsync(
        Guid tenantId,
        Func<IServiceProvider, CancellationToken, Task> work,
        CancellationToken cancellationToken = default);
}
