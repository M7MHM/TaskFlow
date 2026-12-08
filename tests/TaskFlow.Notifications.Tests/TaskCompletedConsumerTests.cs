using TaskFlow.Notifications.Tests.Infrastructure;

namespace TaskFlow.Notifications.Tests;

/// <summary>
/// The consumer stores one notification per event, under the event's tenant, and is idempotent: the same EventId
/// never produces a second notification, whichever of the two guards (inbox or unique EventId index) catches it.
/// </summary>
[Collection(NotificationsCollection.Name)]
public sealed class TaskCompletedConsumerTests(NotificationsFactory factory)
{
    [Fact]
    public async Task ConsumingAnEvent_StoresOneNotification_WithTheEventsTenant()
    {
        var integrationEvent = NotificationsFactory.NewEvent(Guid.NewGuid(), "Write the changelog");

        await factory.PublishAndWaitAsync(integrationEvent, integrationEvent.EventId);

        var notification = Assert.Single(await factory.NotificationsForEventAsync(integrationEvent.EventId));
        Assert.Equal(integrationEvent.TenantId, notification.TenantId);
        Assert.Equal(integrationEvent.ProjectId, notification.ProjectId);
        Assert.Equal(integrationEvent.TaskId, notification.TaskId);
        Assert.Equal("Task 'Write the changelog' was completed.", notification.Message);
        Assert.Equal(7, notification.Id.Version);

        Assert.Equal(1, factory.Acknowledged(integrationEvent.EventId));
        Assert.Equal(0, factory.Faults(integrationEvent.EventId));
    }

    [Fact]
    public async Task TheSameMessageDeliveredTwice_StoresExactlyOneNotification()
    {
        // Same EventId and same MessageId: what a broker redelivery or an outbox re-send looks like.
        // Caught by the inbox: the second delivery is acknowledged without running the consumer.
        var integrationEvent = NotificationsFactory.NewEvent(Guid.NewGuid());

        await factory.PublishAndWaitAsync(integrationEvent, integrationEvent.EventId);
        await factory.PublishAndWaitAsync(integrationEvent, integrationEvent.EventId);

        Assert.Single(await factory.NotificationsForEventAsync(integrationEvent.EventId));

        // Both deliveries were acknowledged (the second as already handled), and nothing failed or went to the error queue.
        Assert.Equal(2, factory.Acknowledged(integrationEvent.EventId));
        Assert.Equal(0, factory.Faults(integrationEvent.EventId));
    }

    [Fact]
    public async Task TheSameEventUnderTwoMessageIds_StoresExactlyOneNotification_WithoutFaulting()
    {
        // Same EventId but a different MessageId (the event was published again): invisible to the inbox, caught by
        // the unique EventId index and treated as "already processed", not as a failure.
        var integrationEvent = NotificationsFactory.NewEvent(Guid.NewGuid());
        var secondMessageId = Guid.NewGuid();

        await factory.PublishAndWaitAsync(integrationEvent, integrationEvent.EventId);
        await factory.PublishAndWaitAsync(integrationEvent, secondMessageId);

        Assert.Single(await factory.NotificationsForEventAsync(integrationEvent.EventId));

        // The duplicate was acknowledged as already processed instead of failing (no retries, no error queue).
        Assert.Equal(1, factory.Acknowledged(integrationEvent.EventId));
        Assert.Equal(1, factory.Acknowledged(secondMessageId));
        Assert.Equal(0, factory.Faults(integrationEvent.EventId));
        Assert.Equal(0, factory.Faults(secondMessageId));
    }
}
