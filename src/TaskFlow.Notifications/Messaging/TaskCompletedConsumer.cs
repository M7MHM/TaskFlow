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

        var notification = Notification.ForCompletedTask(integrationEvent, timeProvider.GetUtcNow().UtcDateTime);
        dbContext.Notifications.Add(notification);

        try
        {
            // Inside the inbox transaction EF Core saves behind a savepoint, so a duplicate insert does not abort the
            // transaction and the inbox row still commits.
            await dbContext.SaveChangesAsync(context.CancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateEvent(exception))
        {
            // The inbox misses the same event under a new message id or after its cleanup; the unique index catches it.
            // Already processed, so acknowledge it instead of retrying.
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
