using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Application.Abstractions;
using TaskFlow.Infrastructure.HealthChecks;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.Infrastructure.Messaging;

/// <summary>Which message transport the bus uses (configuration key <see cref="MessagingRegistration.TransportKey"/>).</summary>
/// <remarks>
/// Deliberately duplicated in TaskFlow.Notifications (Messaging/MessagingRegistration): the services share only
/// TaskFlow.Contracts. Keep the names and the "Messaging:Transport" key identical in both copies.
/// </remarks>
public enum MessagingTransport
{
    /// <summary>RabbitMQ through <c>ConnectionStrings:RabbitMq</c>. The default.</summary>
    RabbitMq,

    /// <summary>In-process transport: no broker, messages never leave the process. For tests and local experiments.</summary>
    InMemory,
}

internal static class MessagingRegistration
{
    public const string TransportKey = "Messaging:Transport";
    public const string RabbitMqConnectionStringName = "RabbitMq";

    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var transport = GetTransport(configuration);

        services.AddScoped<IIntegrationEventPublisher, MassTransitIntegrationEventPublisher>();

        services.AddMassTransit(bus =>
        {
            bus.SetKebabCaseEndpointNameFormatter();

            // Bus health (connected to the broker, endpoints running) is part of readiness.
            bus.ConfigureHealthCheckOptions(options =>
            {
                options.Name = "message-bus";
                options.Tags.Add(HealthCheckTags.Ready);
            });

            bus.AddTenantDbContextOutbox();

            switch (transport)
            {
                case MessagingTransport.RabbitMq:
                    var connectionString = configuration.GetConnectionString(RabbitMqConnectionStringName);
                    if (string.IsNullOrWhiteSpace(connectionString))
                    {
                        throw new InvalidOperationException(
                            $"Connection string '{RabbitMqConnectionStringName}' is not configured " +
                            $"({TransportKey} is {MessagingTransport.RabbitMq}).");
                    }

                    bus.UsingRabbitMq((context, cfg) =>
                    {
                        // amqp://user:password@host:port[/vhost]: credentials and vhost are read from the URI.
                        cfg.Host(new Uri(connectionString));
                        cfg.ConfigureEndpoints(context);
                    });
                    break;

                case MessagingTransport.InMemory:
                    bus.UsingInMemory((context, cfg) => cfg.ConfigureEndpoints(context));
                    break;
            }
        });

        return services;
    }

    /// <summary>
    /// Transactional outbox on <see cref="TenantDbContext"/>. Shared with the integration tests, which must re-apply it
    /// when they swap the bus for the MassTransit test harness (the harness removes the scoped outbox registration).
    /// </summary>
    internal static void AddTenantDbContextOutbox(this IBusRegistrationConfigurator bus) =>
        bus.AddEntityFrameworkOutbox<TenantDbContext>(outbox =>
        {
            // Row locks with FOR UPDATE SKIP LOCKED, so several API instances can deliver without double-sending.
            outbox.UsePostgres();

            // The API consumes nothing, so the inbox table is never written and needs no cleanup job.
            outbox.DisableInboxCleanupService();

            // Bus outbox: IPublishEndpoint/ISendEndpointProvider resolved from a scope (outside a consumer) write to
            // the outbox tables through the scope's TenantDbContext instead of sending to the broker. A hosted
            // delivery service sends committed rows afterwards: it is woken up as soon as a scope that saved outbox
            // rows is disposed, and otherwise polls every QueryDelay (rows committed by another API instance or left
            // behind by a crash).
            outbox.UseBusOutbox();
        });

    private static MessagingTransport GetTransport(IConfiguration configuration)
    {
        var value = configuration[TransportKey];

        if (string.IsNullOrWhiteSpace(value))
        {
            return MessagingTransport.RabbitMq;
        }

        return Enum.TryParse<MessagingTransport>(value, ignoreCase: true, out var transport)
               && Enum.IsDefined(transport)
            ? transport
            : throw new InvalidOperationException(
                $"'{value}' is not a valid {TransportKey}. Use {MessagingTransport.RabbitMq} or {MessagingTransport.InMemory}.");
    }
}
