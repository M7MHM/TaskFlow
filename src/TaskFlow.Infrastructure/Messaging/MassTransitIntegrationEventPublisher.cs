using MassTransit;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Messaging;

internal sealed class MassTransitIntegrationEventPublisher(
    IPublishEndpoint publishEndpoint,
    IntegrationEventWindow integrationEventWindow) : IIntegrationEventPublisher
{
    public Task PublishAsync<T>(T integrationEvent, Guid eventId, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (!integrationEventWindow.IsOpen)
        {
            throw new InvalidOperationException(
                "Integration events can only be published from a domain event handler while TenantDbContext is saving. " +
                "Anywhere else the event would be lost.");
        }

        return publishEndpoint.Publish(integrationEvent, context => context.MessageId = eventId, cancellationToken);
    }
}
