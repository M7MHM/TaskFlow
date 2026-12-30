using MassTransit;
using TaskFlow.Notifications.Persistence;

namespace TaskFlow.Notifications.Messaging;

public sealed class TaskCompletedConsumerDefinition : ConsumerDefinition<TaskCompletedConsumer>
{
    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<TaskCompletedConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        // Retry must wrap the outbox, so every attempt gets a fresh transaction.
        endpointConfigurator.UseMessageRetry(retry =>
            retry.Incremental(3, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(300)));

        endpointConfigurator.UseEntityFrameworkOutbox<NotificationsDbContext>(context);
    }
}
