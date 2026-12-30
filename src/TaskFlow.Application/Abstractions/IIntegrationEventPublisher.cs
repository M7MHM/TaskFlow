namespace TaskFlow.Application.Abstractions;

public interface IIntegrationEventPublisher
{
    Task PublishAsync<T>(T integrationEvent, Guid eventId, CancellationToken cancellationToken = default)
        where T : class;
}
