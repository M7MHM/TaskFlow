using MassTransit;
using TaskFlow.Application.Abstractions;

namespace TaskFlow.Infrastructure.Messaging;

/// <summary>
/// <see cref="IIntegrationEventPublisher"/> over MassTransit's scoped <see cref="IPublishEndpoint"/>.
/// </summary>
/// <remarks>
/// Because the bus outbox is enabled on <c>TenantDbContext</c> (see <see cref="MessagingRegistration"/>), the scoped
/// publish endpoint does not talk to the broker: it adds OutboxMessage/OutboxState rows to the request's
/// TenantDbContext, so they are saved in the same transaction as the business change.
/// </remarks>
internal sealed class MassTransitIntegrationEventPublisher(IPublishEndpoint publishEndpoint) : IIntegrationEventPublisher
{
    public Task PublishAsync<T>(T integrationEvent, Guid eventId, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        // MessageId = EventId: a redelivery of the same event carries the same message id, which is what the
        // consumer-side inbox deduplicates on.
        return publishEndpoint.Publish(integrationEvent, context => context.MessageId = eventId, cancellationToken);
    }
}
