using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TaskFlow.Domain.Common;
using TaskFlow.Infrastructure.Messaging;

namespace TaskFlow.Infrastructure.Persistence.Interceptors;

internal sealed class DomainEventsDispatcherInterceptor(
    IPublisher publisher,
    IntegrationEventWindow integrationEventWindow) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
        throw new NotSupportedException("Use SaveChangesAsync: domain events are dispatched asynchronously.");

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        var wasOpen = integrationEventWindow.IsOpen;
        integrationEventWindow.IsOpen = eventData.Context is TenantDbContext;

        try
        {
            await DispatchDomainEventsAsync(eventData.Context, cancellationToken);
        }
        finally
        {
            integrationEventWindow.IsOpen = wasOpen;
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private async Task DispatchDomainEventsAsync(DbContext? context, CancellationToken cancellationToken)
    {
        if (context is null)
        {
            return;
        }

        while (true)
        {
            var aggregates = context.ChangeTracker
                .Entries<AggregateRoot>()
                .Select(entry => entry.Entity)
                .Where(aggregate => aggregate.DomainEvents.Count > 0)
                .ToList();

            if (aggregates.Count == 0)
            {
                return;
            }

            var domainEvents = aggregates
                .SelectMany(aggregate => aggregate.DomainEvents)
                .ToList();

            // Cleared before publishing, so saving again after a failure does not dispatch them twice.
            foreach (var aggregate in aggregates)
            {
                aggregate.ClearDomainEvents();
            }

            foreach (var domainEvent in domainEvents)
            {
                await publisher.Publish(domainEvent, cancellationToken);
            }
        }
    }
}
