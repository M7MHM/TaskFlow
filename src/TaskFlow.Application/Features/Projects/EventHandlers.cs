using MediatR;
using Microsoft.Extensions.Logging;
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

internal sealed class TaskCompletedEventHandler(ILogger<TaskCompletedEventHandler> logger)
    : INotificationHandler<TaskCompletedDomainEvent>
{
    public Task Handle(TaskCompletedDomainEvent notification, CancellationToken cancellationToken)
    {
        // Phase 9: publish an integration event to RabbitMQ from here.
        logger.LogInformation(
            "Task {TaskId} '{TaskTitle}' completed in project {ProjectId}",
            notification.TaskId,
            notification.Title,
            notification.ProjectId);

        return Task.CompletedTask;
    }
}
