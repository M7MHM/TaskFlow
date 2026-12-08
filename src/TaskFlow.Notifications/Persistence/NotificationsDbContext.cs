using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace TaskFlow.Notifications.Persistence;

/// <summary>
/// The Notifications service's own database (database-per-service): no other service reads or writes it.
/// </summary>
public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    /// <summary>Unique index on <see cref="Notification.EventId"/>; its violation means "event already processed".</summary>
    public const string EventIdIndexName = "IX_Notifications_EventId";

    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Notification>(builder =>
        {
            builder.ToTable("Notifications");

            builder.HasKey(n => n.Id);
            builder.Property(n => n.Id).ValueGeneratedNever();

            builder.Property(n => n.EventId).IsRequired();
            builder.HasIndex(n => n.EventId)
                .IsUnique()
                .HasDatabaseName(EventIdIndexName);

            // Every read filters on the tenant and sorts newest first: TenantId leads the index.
            builder.Property(n => n.TenantId).IsRequired();
            builder.HasIndex(n => new { n.TenantId, n.CreatedAtUtc });

            builder.Property(n => n.ProjectId).IsRequired();
            builder.Property(n => n.TaskId).IsRequired();

            builder.Property(n => n.Message)
                .HasMaxLength(Notification.MessageMaxLength)
                .IsRequired();

            builder.Property(n => n.CreatedAtUtc).IsRequired();
        });

        // MassTransit consumer inbox/outbox tables (deduplication of received messages, see TaskCompletedConsumerDefinition).
        modelBuilder.AddInboxStateEntity();
        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();
    }
}
