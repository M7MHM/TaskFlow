using MassTransit;
using TaskFlow.Notifications.Health;
using TaskFlow.Notifications.Persistence;

namespace TaskFlow.Notifications.Messaging;

/// <summary>Which message transport the bus uses (configuration key <see cref="MessagingRegistration.TransportKey"/>).</summary>
/// <remarks>
/// Deliberately duplicated from TaskFlow.Infrastructure (Messaging/MessagingRegistration): the services share only
/// TaskFlow.Contracts. Keep the names and the "Messaging:Transport" key identical in both copies.
/// </remarks>
public enum MessagingTransport
{
    /// <summary>RabbitMQ through <c>ConnectionStrings:RabbitMq</c>. The default.</summary>
    RabbitMq,

    /// <summary>In-process transport: no broker. For tests and local experiments.</summary>
    InMemory,
}

public static class MessagingRegistration
{
    public const string TransportKey = "Messaging:Transport";
    public const string RabbitMqConnectionStringName = "RabbitMq";

    /// <summary>Queue-name prefix: the consumer listens on "notifications-task-completed".</summary>
    public const string EndpointPrefix = "notifications";

    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var transport = GetTransport(configuration);

        services.AddMassTransit(bus =>
        {
            // Bus health (connected to the broker, consumer endpoint running) is part of readiness.
            bus.ConfigureHealthCheckOptions(options =>
            {
                options.Name = "message-bus";
                options.Tags.Add(HealthEndpoints.ReadyTag);
            });

            // Kebab-case queue names, prefixed with the service name so queues of different services never collide on
            // a shared broker. Every service that subscribes gets its own queue bound to the event's exchange.
            bus.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(EndpointPrefix, includeNamespace: false));

            bus.AddEntityFrameworkOutbox<NotificationsDbContext>(outbox =>
            {
                outbox.UsePostgres();

                // How long consumed message ids are remembered by the inbox (InboxState rows are cleaned up afterwards).
                // Past this window the unique EventId index still prevents duplicates.
                outbox.DuplicateDetectionWindow = TimeSpan.FromMinutes(30);
            });

            bus.AddConsumer<TaskCompletedConsumer, TaskCompletedConsumerDefinition>();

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
