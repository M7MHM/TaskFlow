using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TaskFlow.Domain.Common;

namespace TaskFlow.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Dispatches the domain events raised by tracked aggregates while SaveChanges runs, BEFORE anything is written.
/// </summary>
/// <remarks>
/// <para>
/// Why before the commit (SavingChanges) and not after it (SavedChanges): handlers may stage more changes on the same
/// DbContext, most importantly the transactional outbox rows of integration events. Anything added to the change tracker
/// in SavingChanges is part of THIS SaveChanges, so it is written in the same database transaction as the change that
/// raised the event: the outbox row exists if and only if the change was committed. Dispatching after the commit could
/// only stage rows that nobody saves (or would need a second, non-atomic save).
/// </para>
/// <para>
/// Trade-off: handlers now run inside the save. If a handler throws, SaveChanges throws and NOTHING is committed, which
/// is what we want (no change without its event, no event without its change). Handlers must therefore be fast and must
/// not perform external side effects (HTTP calls, direct broker publishes, e-mails), because the save can still fail
/// after they ran (a later interceptor such as the tenant guard, a constraint violation, a concurrency conflict): such
/// work belongs in a consumer of an integration event. Handlers must not call SaveChanges themselves.
/// </para>
/// <para>
/// Events are cleared from the aggregates before they are published, so they are dispatched exactly once even if the
/// save fails and the same context is saved again. Handlers may raise further domain events on tracked aggregates;
/// those are dispatched in the next round until none are left.
/// </para>
/// <para>Used by both TenantDbContext and CatalogDbContext.</para>
/// </remarks>
internal sealed class DomainEventsDispatcherInterceptor(IPublisher publisher) : SaveChangesInterceptor
{
    // Synchronous SaveChanges would have to block on async handlers (sync-over-async: thread-pool starvation and
    // deadlock risk), so it is refused outright. Nothing in the solution calls it; MassTransit's outbox saves async too.
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
        throw new NotSupportedException("Use SaveChangesAsync: domain events are dispatched asynchronously.");

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        await DispatchDomainEventsAsync(eventData.Context, cancellationToken);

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
