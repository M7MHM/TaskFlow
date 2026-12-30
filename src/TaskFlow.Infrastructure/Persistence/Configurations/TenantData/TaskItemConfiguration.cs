using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Infrastructure.Persistence.Configurations.TenantData;

internal sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    private const int EnumMaxLength = 20;

    public void Configure(EntityTypeBuilder<TaskItem> builder)
    {
        builder.ToTable("Tasks");

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.ProjectId).IsRequired();
        builder.HasIndex(t => t.ProjectId);

        builder.Property(t => t.Title)
            .HasConversion(title => title.Value, value => TaskTitle.Create(value).Value)
            .HasMaxLength(TaskTitle.MaxLength)
            .IsRequired();

        builder.Property(t => t.Status)
            .HasConversion<string>()
            .HasMaxLength(EnumMaxLength)
            .IsRequired();

        builder.Property(t => t.Priority)
            .HasConversion<string>()
            .HasMaxLength(EnumMaxLength)
            .IsRequired();

        builder.Property(t => t.DueDateUtc);

        builder.Property(t => t.CompletedAtUtc);

        builder.Property(t => t.CreatedAtUtc).IsRequired();

        // PostgreSQL's xmin as the concurrency token: without it, two parallel requests could both complete the task
        // and publish two events.
        builder.Property<uint>("Version").IsRowVersion();
    }
}
