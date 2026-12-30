using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Tenancy;

internal sealed class TenantRunner(IServiceScopeFactory scopeFactory) : ITenantRunner
{
    public async Task RunAsync(
        Guid tenantId,
        Func<IServiceProvider, CancellationToken, Task> work,
        CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogDbContext>();
        if (!await catalog.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken))
        {
            throw new InvalidOperationException($"Tenant '{tenantId}' does not exist.");
        }

        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);

        await work(scope.ServiceProvider, cancellationToken);
    }
}
