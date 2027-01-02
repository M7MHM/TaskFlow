using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Infrastructure.Persistence.Configurations.TenantData;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("Projects");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Ignore(p => p.DomainEvents);

        builder.Property(p => p.Name)
            .HasConversion(name => name.Value, value => ProjectName.Create(value).Value)
            .HasMaxLength(ProjectName.MaxLength)
            .IsRequired();

        builder.Property(p => p.Description)
            .HasMaxLength(Project.DescriptionMaxLength);

        builder.Property(p => p.CreatedByUserId).IsRequired();

        builder.Property(p => p.IsArchived).IsRequired();

        builder.Property(p => p.TasksRevision).IsRequired();

        builder.Property(p => p.CreatedAtUtc).IsRequired();

        builder.Property<uint>("Version").IsRowVersion();

        builder.HasMany(p => p.Tasks)
            .WithOne()
            .HasForeignKey(t => t.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(p => p.Tasks)
            .HasField("_tasks")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
