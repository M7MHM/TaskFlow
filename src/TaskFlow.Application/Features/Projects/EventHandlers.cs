using MediatR;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Abstractions;
using TaskFlow.Contracts;
using TaskFlow.Domain.Projects;

namespace TaskFlow.Application.Features.Projects;

internal sealed class ProjectCreatedEventHandler(ILogger<ProjectCreatedEventHandler> logger)
    : INotificationHandler<ProjectCreatedDomainEvent>
{
    public Task Handle(ProjectCreatedDomainEvent notification, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Project {ProjectId} '{ProjectName}' created",
            notification.ProjectId,
            notification.Name);

        return Task.CompletedTask;
    }
}

internal sealed class TaskCompletedEventHandler(
    ITenantProvider tenantProvider,
    IIntegrationEventPublisher integrationEventPublisher,
    ILogger<TaskCompletedEventHandler> logger)
    : INotificationHandler<TaskCompletedDomainEvent>
{
    public async Task Handle(TaskCompletedDomainEvent notification, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Task {TaskId} '{TaskTitle}' completed in project {ProjectId}",
            notification.TaskId,
            notification.Title,
            notification.ProjectId);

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
