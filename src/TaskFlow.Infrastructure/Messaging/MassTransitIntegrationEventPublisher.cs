using MassTransit;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Messaging;

internal sealed class MassTransitIntegrationEventPublisher(IPublishEndpoint publishEndpoint) : IIntegrationEventPublisher
{
    public Task PublishAsync<T>(T integrationEvent, Guid eventId, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        // Consumers deduplicate on the message id, so a redelivery of the same event must carry the same one.
        return publishEndpoint.Publish(integrationEvent, context => context.MessageId = eventId, cancellationToken);
    }
}
