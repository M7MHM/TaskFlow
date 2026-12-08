using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Infrastructure.Persistence
{
    public sealed class TenantDbContext(
        DbContextOptions<TenantDbContext> options,
        ITenantProvider tenantProvider) : DbContext(options), ITenantDbContext
    {
        public const string MigrationsHistoryTable = "__EFMigrationsHistory_Tenant";

        private static readonly MethodInfo ApplyTenantFilterMethod =
            typeof(TenantDbContext).GetMethod(nameof(ApplyTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;

        public DbSet<Project> Projects => Set<Project>();
        public DbSet<TaskItem> Tasks => Set<TaskItem>();

        private Guid CurrentTenantId => tenantProvider.TenantId;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(
                typeof(TenantDbContext).Assembly,
                t => t.Namespace?.EndsWith(".Configurations.TenantData", StringComparison.Ordinal) == true);

            var clrTypes = modelBuilder.Model.GetEntityTypes()
                .Select(t => t.ClrType)
                .ToList();

            foreach (var clrType in clrTypes)
            {
                if (!typeof(ITenantEntity).IsAssignableFrom(clrType))
                {
                    throw new InvalidOperationException(
                        $"'{clrType.Name}' is mapped in TenantDbContext but does not implement ITenantEntity, " +
                        "so it would be readable across tenants. Implement ITenantEntity or map it in CatalogDbContext.");
                }

                ApplyTenantFilterMethod.MakeGenericMethod(clrType).Invoke(this, [modelBuilder]);
            }

            modelBuilder.Entity<TaskItem>().HasIndex(t => new { t.TenantId, t.ProjectId });
        }

        private void ApplyTenantFilter<TEntity>(ModelBuilder modelBuilder)
            where TEntity : class, ITenantEntity
        {
            var builder = modelBuilder.Entity<TEntity>();

            builder.Property<Guid>(nameof(ITenantEntity.TenantId)).IsRequired();
            builder.HasIndex(nameof(ITenantEntity.TenantId));

            builder.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        }
    }
}