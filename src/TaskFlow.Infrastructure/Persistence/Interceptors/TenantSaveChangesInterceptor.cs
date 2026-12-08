using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Common;

namespace TaskFlow.Infrastructure.Persistence.Interceptors
{
    internal sealed class TenantSaveChangesInterceptor(ITenantProvider tenantProvider)
        : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(
            DbContextEventData eventData, InterceptionResult<int> result)
        {
            ApplyTenantRules(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ApplyTenantRules(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private void ApplyTenantRules(DbContext? context)
        {
            if (context is null)
                return;

            var tenantId = tenantProvider.TenantId;

            foreach (var entry in context.ChangeTracker.Entries<ITenantEntity>())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        entry.Entity.SetTenant(tenantId);
                        break;

                    case EntityState.Modified:
                    case EntityState.Deleted:
                        var originalTenantId =
                            (Guid)entry.Property(nameof(ITenantEntity.TenantId)).OriginalValue!;

                        if (originalTenantId != tenantId || entry.Entity.TenantId != tenantId)
                            throw new InvalidOperationException("Cross-tenant write blocked.");
                        break;
                }
            }
        }
    }
}