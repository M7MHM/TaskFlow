using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TaskFlow.Application.Abstractions;
using TaskFlow.Infrastructure.HealthChecks;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.Infrastructure.Messaging;

// Duplicated in TaskFlow.Notifications on purpose: keep the names and the "Messaging:Transport" key identical.
public enum MessagingTransport
{
    RabbitMq,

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

            bus.ConfigureHealthCheckOptions(options =>
            {
                options.Name = "message-bus";
                // Not Unhealthy: the outbox holds events until the broker is back, so the API can keep serving.
                options.MinimalFailureStatus = HealthStatus.Degraded;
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

    internal static void AddTenantDbContextOutbox(this IBusRegistrationConfigurator bus) =>
        bus.AddEntityFrameworkOutbox<TenantDbContext>(outbox =>
        {
            outbox.UsePostgres();

            outbox.DisableInboxCleanupService();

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
