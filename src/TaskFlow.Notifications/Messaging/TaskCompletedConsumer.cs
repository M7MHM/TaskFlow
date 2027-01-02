using System.Diagnostics;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TaskFlow.Contracts;
using TaskFlow.Notifications.Persistence;

namespace TaskFlow.Notifications.Messaging;

public sealed class TaskCompletedConsumer(
    NotificationsDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<TaskCompletedConsumer> logger) : IConsumer<TaskCompletedIntegrationEvent>
{
    public async Task Consume(ConsumeContext<TaskCompletedIntegrationEvent> context)
    {
        var integrationEvent = context.Message;
        var tenantId = integrationEvent.TenantId.ToString();

        Activity.Current?.SetTag("tenant.id", tenantId);
        using var scope = logger.BeginScope("tenant.id:{tenant.id}", tenantId);

        var notification = Notification.ForCompletedTask(integrationEvent, timeProvider.GetUtcNow().UtcDateTime);
        dbContext.Notifications.Add(notification);

        try
        {
            await dbContext.SaveChangesAsync(context.CancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateEvent(exception))
        {
            dbContext.Entry(notification).State = EntityState.Detached;

            logger.LogInformation(
                "Event {EventId} (message {MessageId}) was already processed; skipping duplicate",
                integrationEvent.EventId,
                context.MessageId);
            return;
        }

        logger.LogInformation(
            "Stored notification {NotificationId} for task {TaskId} of tenant {TenantId}",
            notification.Id,
            integrationEvent.TaskId,
            integrationEvent.TenantId);
    }

    private static bool IsDuplicateEvent(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: NotificationsDbContext.EventIdIndexName,
        };
}
