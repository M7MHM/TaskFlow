using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Domain.Common;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// TenantEntitiesOnlyConvention must reject any non-tenant entity in a tenant model (it would have no query filter)
/// while accepting a model of tenant entities only. Pure model building: no database connection is opened.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ConventionTests
{
    [Fact]
    public void Model_WithNonTenantEntity_IsRejected()
    {
        using var context = new LeakyContext();

        var ex = Assert.Throws<InvalidOperationException>(() => context.Model);

        Assert.Contains(nameof(PlainEntity), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Model_WithOnlyTenantEntities_Builds()
    {
        using var context = new TenantOnlyContext();

        var entityType = Assert.Single(context.Model.GetEntityTypes());
        Assert.Equal(typeof(TenantOwnedEntity), entityType.ClrType);
    }

    private static DbContextOptions<TContext> Options<TContext>()
        where TContext : DbContext =>
        // The provider is needed to build a relational model; the connection string is never used.
        new DbContextOptionsBuilder<TContext>()
            .UseNpgsql("Host=model-only.invalid")
            .Options;

    public sealed class PlainEntity
    {
        public Guid Id { get; set; }
    }

    public sealed class TenantOwnedEntity : ITenantEntity
    {
        public Guid Id { get; set; }

        public Guid TenantId { get; private set; }

        public void SetTenant(Guid TenantId) => this.TenantId = TenantId;
    }

    private sealed class LeakyContext() : DbContext(Options<LeakyContext>())
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            configurationBuilder.Conventions.Add(_ => new TenantEntitiesOnlyConvention());

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TenantOwnedEntity>();
            modelBuilder.Entity<PlainEntity>();
        }
    }

    private sealed class TenantOnlyContext() : DbContext(Options<TenantOnlyContext>())
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            configurationBuilder.Conventions.Add(_ => new TenantEntitiesOnlyConvention());

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<TenantOwnedEntity>();
    }
}
