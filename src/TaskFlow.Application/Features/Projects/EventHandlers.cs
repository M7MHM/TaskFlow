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

/// <summary>
/// Turns the internal domain event into the public <see cref="TaskCompletedIntegrationEvent"/> for other services.
/// </summary>
/// <remarks>
/// Runs inside <c>SaveChangesAsync</c>, before the commit (see DomainEventsDispatcherInterceptor), so the outbox row
/// written by <see cref="IIntegrationEventPublisher"/> is committed in the same transaction as the task change.
/// </remarks>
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

        // The tenant is the one resolved for this request from the token. The project was loaded through the tenant
        // query filter, and the tenant SaveChanges interceptor blocks writes to other tenants' rows in this same save,
        // so the event can never be committed under a tenant that does not own the task.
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
