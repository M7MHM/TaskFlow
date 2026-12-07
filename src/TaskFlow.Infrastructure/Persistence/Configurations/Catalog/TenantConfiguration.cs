using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskFlow.Domain.Tenants;

namespace TaskFlow.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("Tenants");

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Ignore(t => t.DomainEvents);

        builder.Property(t => t.Name)
            .HasMaxLength(Tenant.NameMaxLength)
            .IsRequired();

        builder.Property(t => t.Slug)
            .HasConversion(slug => slug.Value, value => TenantSlug.Create(value).Value)
            .HasMaxLength(TenantSlug.MaxLength)
            .IsRequired();

        builder.HasIndex(t => t.Slug).IsUnique();

        builder.Property(t => t.IsActive).IsRequired();

        builder.Property(t => t.CreatedAtUtc).IsRequired();
    }
}
