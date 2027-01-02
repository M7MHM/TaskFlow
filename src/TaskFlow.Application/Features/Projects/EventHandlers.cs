using MediatR;
using TaskFlow.Application.Abstractions;
using TaskFlow.Contracts;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

internal sealed class TaskCompletedEventHandler(
    ITenantProvider tenantProvider,
    IIntegrationEventPublisher integrationEventPublisher)
    : INotificationHandler<TaskCompletedDomainEvent>
{
    public async Task Handle(TaskCompletedDomainEvent notification, CancellationToken cancellationToken)
    {
        var integrationEvent = new TaskCompletedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            TenantId: tenantProvider.TenantId,
            ProjectId: notification.ProjectId,
            TaskId: notification.TaskId,
            Title: notification.Title,
            CompletedAtUtc: notification.OccurredOnUtc);

        await integrationEventPublisher.PublishAsync(integrationEvent, integrationEvent.EventId, cancellationToken);
    }
}
