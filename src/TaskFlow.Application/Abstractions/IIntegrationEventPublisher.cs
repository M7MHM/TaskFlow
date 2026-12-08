namespace TaskFlow.Application.Abstractions;

/// <summary>
/// Publishes integration events (messages for OTHER services) through the transactional outbox.
/// </summary>
/// <remarks>
/// <para>
/// Publishing does NOT send anything immediately: the message is written to the outbox table of the tenant
/// database through the current request's <see cref="ITenantDbContext"/>, and is committed (or rolled back)
/// together with the business change by the same <c>SaveChangesAsync</c>. A background service delivers committed
/// outbox rows to the broker afterwards. So a message is published if and only if the change was committed.
/// </para>
/// <para>
/// Call it from domain event handlers of tenant data, which run inside <c>SaveChangesAsync</c> before the commit.
/// Calling it elsewhere only stages the message: it is persisted by the next <c>SaveChangesAsync</c> of the
/// tenant context in the same scope, or dropped if there is none.
/// </para>
/// </remarks>
public interface IIntegrationEventPublisher
{
    /// <summary>
    /// Stages <paramref name="integrationEvent"/> in the outbox. <paramref name="eventId"/> becomes the transport
    /// message id, so consumers can deduplicate redeliveries of the same event.
    /// </summary>
    Task PublishAsync<T>(T integrationEvent, Guid eventId, CancellationToken cancellationToken = default)
        where T : class;
}
