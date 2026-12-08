using MassTransit;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TaskFlow.Contracts;
using TaskFlow.Notifications.Persistence;

namespace TaskFlow.Notifications.Messaging;

/// <summary>Stores one notification per <see cref="TaskCompletedIntegrationEvent"/>.</summary>
/// <remarks>
/// Idempotency has two layers:
/// <list type="number">
/// <item>The MassTransit EF inbox (configured in <see cref="TaskCompletedConsumerDefinition"/>) records every
/// (MessageId, consumer) it handled, so a redelivery of the same message never reaches this class. The producer uses
/// the EventId as MessageId, so this covers broker redeliveries and outbox re-sends of the same event.</item>
/// <item>The unique index on <see cref="Notification.EventId"/> is the second guard, for anything the inbox cannot see:
/// the same EventId under a different MessageId (a re-publish), or a redelivery after the inbox row was cleaned up.
/// A violation of exactly that index means "already processed" and is acknowledged, not retried or faulted.</item>
/// </list>
/// </remarks>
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
            // Runs inside the inbox transaction opened by UseEntityFrameworkOutbox. Saving within an existing transaction
            // makes EF Core create a savepoint first and roll back to it on failure, so a duplicate insert does not
            // abort the surrounding transaction: the inbox state is still committed afterwards.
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
