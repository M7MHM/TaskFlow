using MassTransit;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Common;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// TenantEntitiesOnlyConvention must reject any non-tenant entity in a tenant model (it would have no query filter)
/// while accepting a model of tenant entities only, plus exactly the MassTransit outbox/inbox infrastructure types.
/// Pure model building: no database connection is opened.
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

    private static readonly Type[] MassTransitOutboxTypes = [typeof(InboxState), typeof(OutboxMessage), typeof(OutboxState)];

    [Fact]
    public void Model_WithMassTransitOutboxEntities_Builds()
    {
        using var context = new OutboxContext();

        var mappedTypes = context.Model.GetEntityTypes().Select(t => t.ClrType).ToHashSet();

        Assert.Equal([typeof(TenantOwnedEntity), .. MassTransitOutboxTypes], mappedTypes);
    }

    [Fact]
    public void Model_WithMassTransitOutboxEntitiesAndANonTenantEntity_IsRejected()
    {
        using var context = new OutboxAndLeakyContext();

        var ex = Assert.Throws<InvalidOperationException>(() => context.Model);

        Assert.Contains(nameof(PlainEntity), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TenantDbContext_FiltersEveryTenantEntity_AndLeavesOnlyTheOutboxTablesUnfiltered()
    {
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseNpgsql("Host=model-only.invalid")
            .Options;
        using var context = new TenantDbContext(options, new NoTenantProvider());

        var entityTypes = context.Model.GetEntityTypes().ToList();

        var unfiltered = entityTypes
            .Where(t => t.GetDeclaredQueryFilters().Count == 0)
            .Select(t => t.ClrType)
            .ToHashSet();
        Assert.Equal(MassTransitOutboxTypes.ToHashSet(), unfiltered);

        Assert.All(
            entityTypes.Where(t => !unfiltered.Contains(t.ClrType)),
            t => Assert.True(typeof(ITenantEntity).IsAssignableFrom(t.ClrType), $"{t.ClrType.Name} is filtered but not a tenant entity."));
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

    private sealed class NoTenantProvider : ITenantProvider
    {
        public Guid TenantId => throw new InvalidOperationException("Model building must not need a tenant.");

        public bool HasTenant => false;
    }

    private sealed class OutboxContext() : DbContext(Options<OutboxContext>())
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            configurationBuilder.Conventions.Add(_ => new TenantEntitiesOnlyConvention());

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TenantOwnedEntity>();
            modelBuilder.AddInboxStateEntity();
            modelBuilder.AddOutboxMessageEntity();
            modelBuilder.AddOutboxStateEntity();
        }
    }

    private sealed class OutboxAndLeakyContext() : DbContext(Options<OutboxAndLeakyContext>())
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            configurationBuilder.Conventions.Add(_ => new TenantEntitiesOnlyConvention());

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.AddInboxStateEntity();
            modelBuilder.AddOutboxMessageEntity();
            modelBuilder.AddOutboxStateEntity();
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
