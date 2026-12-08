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

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            configurationBuilder.Conventions.Add(_ => new TenantEntitiesOnlyConvention());

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(
                typeof(TenantDbContext).Assembly,
                t => t.Namespace?.EndsWith(".Configurations.TenantData", StringComparison.Ordinal) == true);

            // While OnModelCreating runs, EF conventions may still list transient candidate entity types (for example
            // value objects such as ProjectName) that model cleanup removes later. So only tenant entities are handled
            // here; the "everything mapped must be a tenant entity" rule is enforced on the finalized model by
            // TenantEntitiesOnlyConvention.
            var tenantClrTypes = modelBuilder.Model.GetEntityTypes()
                .Select(t => t.ClrType)
                .Where(typeof(ITenantEntity).IsAssignableFrom)
                .ToList();

            foreach (var clrType in tenantClrTypes)
            {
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