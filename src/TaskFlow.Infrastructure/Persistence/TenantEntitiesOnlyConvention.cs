using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using TaskFlow.Domain.Common;

namespace TaskFlow.Infrastructure.Persistence;

/// <summary>
/// Fails model building if TenantDbContext ends up mapping a type that is not an <see cref="ITenantEntity"/>,
/// because such a type would get no tenant query filter and be readable across tenants.
/// Runs at model finalization (after EF's built-in cleanup has removed transient convention-discovered types),
/// so it checks the model that will actually be used.
/// </summary>
internal sealed class TenantEntitiesOnlyConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            if (!typeof(ITenantEntity).IsAssignableFrom(entityType.ClrType))
            {
                throw new InvalidOperationException(
                    $"'{entityType.ClrType.Name}' is mapped in TenantDbContext but does not implement ITenantEntity, " +
                    "so it would be readable across tenants. Implement ITenantEntity or map it in CatalogDbContext.");
            }
        }
    }
}
