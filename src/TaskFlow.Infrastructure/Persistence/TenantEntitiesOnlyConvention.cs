using MassTransit.EntityFrameworkCoreIntegration;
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
    /// <summary>
    /// The ONLY non-tenant types allowed in a tenant model: MassTransit's transactional outbox/inbox tables.
    /// </summary>
    /// <remarks>
    /// They are safe without a tenant filter because they are messaging infrastructure, not tenant data:
    /// <list type="bullet">
    /// <item>Application code never queries them (no DbSet on ITenantDbContext); only MassTransit's outbox
    /// writer and its delivery service read or write them.</item>
    /// <item>They store serialized outgoing messages and delivery bookkeeping (ids, sequence numbers, locks). The
    /// tenant of each message is carried INSIDE the message, and messages leave only through the broker.</item>
    /// </list>
    /// They must live in TenantDbContext so outbox rows are committed in the same transaction as the tenant data
    /// change that produced them. Listed by exact type (never by name or namespace pattern), so no other type can
    /// slip through.
    /// </remarks>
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
