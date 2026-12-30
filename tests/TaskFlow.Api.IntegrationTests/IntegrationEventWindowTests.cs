using System.Reflection;
using MediatR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Contracts;
using TaskFlow.Domain.Common;
using TaskFlow.Domain.Tenants;
using TaskFlow.Infrastructure.Persistence;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// Publishing an integration event is refused wherever its outbox row would not be saved, instead of losing the event
/// silently. The working case (a domain event handler while TenantDbContext is saving) is covered by OutboxTests.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class IntegrationEventWindowTests(ApiFactory factory)
{
    private const string RefusedMessage =
        "Integration events can only be published from a domain event handler while TenantDbContext is saving. " +
        "Anywhere else the event would be lost.";

    [Fact]
    public async Task PublishingOutsideASave_Throws()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IIntegrationEventPublisher>();
        var integrationEvent = NewIntegrationEvent();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => publisher.PublishAsync(integrationEvent, integrationEvent.EventId, Ct));

        Assert.Equal(RefusedMessage, ex.Message);
    }

    [Fact]
    public async Task PublishingWhileTheCatalogIsSaving_Throws_AndTheTenantIsNotWritten()
    {
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddScoped<INotificationHandler<CatalogTestDomainEvent>, PublishingHandler>()));

        var slug = $"window-{Guid.NewGuid():N}"[..20];
        var tenant = Tenant.Create("Window test", slug, DateTime.UtcNow).Value;
        RaiseDomainEvent(tenant, new CatalogTestDomainEvent(DateTime.UtcNow));

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            catalog.Tenants.Add(tenant);

            // The catalog has no outbox: the row would be staged in a TenantDbContext that nobody saves.
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.SaveChangesAsync(Ct));
            Assert.Equal(RefusedMessage, ex.Message);
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            Assert.False(await catalog.Tenants.AnyAsync(t => t.Id == tenant.Id, Ct));
        }
    }

    private static TaskCompletedIntegrationEvent NewIntegrationEvent() =>
        new(
            EventId: Guid.CreateVersion7(),
            TenantId: Guid.NewGuid(),
            ProjectId: Guid.NewGuid(),
            TaskId: Guid.NewGuid(),
            Title: "Never delivered",
            CompletedAtUtc: DateTime.UtcNow);

    /// <summary>No real Tenant operation raises an event, and Raise is protected: reflection keeps the Domain unchanged.</summary>
    private static void RaiseDomainEvent(AggregateRoot aggregate, IDomainEvent domainEvent)
    {
        var raise = typeof(AggregateRoot).GetMethod("Raise", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(raise);

        raise.Invoke(aggregate, [domainEvent]);
    }

    private sealed record CatalogTestDomainEvent(DateTime OccurredOnUtc) : IDomainEvent;

    private sealed class PublishingHandler(IIntegrationEventPublisher publisher)
        : INotificationHandler<CatalogTestDomainEvent>
    {
        public Task Handle(CatalogTestDomainEvent notification, CancellationToken cancellationToken)
        {
            var integrationEvent = NewIntegrationEvent();
            return publisher.PublishAsync(integrationEvent, integrationEvent.EventId, cancellationToken);
        }
    }
}
