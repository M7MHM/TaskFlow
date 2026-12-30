using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using TaskFlow.Domain.Common;

namespace TaskFlow.Infrastructure.Persistence;

internal sealed class TenantEntitiesOnlyConvention : IModelFinalizingConvention
{
    // The only non-tenant types allowed. Safe without a tenant filter because only MassTransit reads and writes them.
    // Listed by exact type, so nothing else can slip through.
    internal static readonly IReadOnlySet<Type> AllowedInfrastructureTypes = new HashSet<Type>
    {
        typeof(InboxState),
        typeof(OutboxMessage),
        typeof(OutboxState),
    };

    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            if (AllowedInfrastructureTypes.Contains(entityType.ClrType))
            {
                continue;
            }

            if (!typeof(ITenantEntity).IsAssignableFrom(entityType.ClrType))
            {
                throw new InvalidOperationException(
                    $"'{entityType.ClrType.Name}' is mapped in TenantDbContext but does not implement ITenantEntity, " +
                    "so it would be readable across tenants. Implement ITenantEntity or map it in CatalogDbContext.");
            }
        }
    }
}
