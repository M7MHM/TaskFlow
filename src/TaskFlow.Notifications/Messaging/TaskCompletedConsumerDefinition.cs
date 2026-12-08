using MassTransit;
using TaskFlow.Notifications.Persistence;

namespace TaskFlow.Notifications.Messaging;

/// <summary>Receive-endpoint pipeline of <see cref="TaskCompletedConsumer"/>: retry, then inbox/outbox, then consumer.</summary>
public sealed class TaskCompletedConsumerDefinition : ConsumerDefinition<TaskCompletedConsumer>
{
    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<TaskCompletedConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        // Outermost: in-process retries for transient failures (database briefly unavailable, deadlock, ...): 200 ms,
        // 500 ms, 800 ms. It wraps the outbox, so every attempt is a fresh transaction. When all attempts fail, MassTransit
        // moves the message to the endpoint's "_error" queue (notifications-task-completed_error) with the exception in
        // its headers and publishes Fault<TaskCompletedIntegrationEvent>; it is never silently dropped and can be
        // re-queued from there after a fix.
        endpointConfigurator.UseMessageRetry(retry =>
            retry.Incremental(3, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(300)));

        // Idempotency layer 1: the EF consumer inbox/outbox. Each message is handled in one database transaction
        // together with its InboxState row (keyed by MessageId + consumer), so a message that was already consumed is
        // acknowledged without calling the consumer again. Messages the consumer might publish would be held in the
        // outbox until that transaction commits. Layer 2 (unique EventId index) is in TaskCompletedConsumer.
        endpointConfigurator.UseEntityFrameworkOutbox<NotificationsDbContext>(context);
    }
}
