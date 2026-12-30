using MassTransit;
using TaskFlow.Notifications.Health;
using TaskFlow.Notifications.Persistence;

namespace TaskFlow.Notifications.Messaging;

// Duplicated from TaskFlow.Infrastructure on purpose: keep the names and the "Messaging:Transport" key identical.
public enum MessagingTransport
{
    RabbitMq,

    InMemory,
}

public static class MessagingRegistration
{
    public const string TransportKey = "Messaging:Transport";
    public const string RabbitMqConnectionStringName = "RabbitMq";

    public const string EndpointPrefix = "notifications";

    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var transport = GetTransport(configuration);

        services.AddMassTransit(bus =>
        {
            bus.ConfigureHealthCheckOptions(options =>
            {
                options.Name = "message-bus";
                options.Tags.Add(HealthEndpoints.ReadyTag);
            });

            bus.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter(EndpointPrefix, includeNamespace: false));

            bus.AddEntityFrameworkOutbox<NotificationsDbContext>(outbox =>
            {
                outbox.UsePostgres();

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
