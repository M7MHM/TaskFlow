extern alias Notifications;

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notifications::TaskFlow.Notifications.Security;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Trace;
using TaskFlow.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace TaskFlow.EndToEndTests;

/// <summary>
/// One real PostgreSQL server and one real RabbitMQ broker (Testcontainers), with BOTH services hosted in memory on
/// top of them, each with its own configuration exactly as in production: transport RabbitMq, its own database
/// (database-per-service, same server), and the same JWT settings so a token issued by the API is accepted by the
/// Notifications service.
/// </summary>
public sealed class EndToEndFixture : IAsyncLifetime
{
    private const string JwtIssuer = "TaskFlow";
    private const string JwtAudience = "TaskFlow";

    // Generated once per test run and given to BOTH hosts: the Notifications service only accepts tokens signed with
    // the API's key. Random, so no usable secret is ever committed.
    private readonly string _jwtSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17").Build();
    private readonly RabbitMqContainer _broker = new RabbitMqBuilder("rabbitmq:4-management").Build();

    public WebApplicationFactory<Program> Api { get; private set; } = null!;

    public WebApplicationFactory<Notifications::Program> NotificationsService { get; private set; } = null!;

    internal SpanCollector NotificationsSpans { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_database.StartAsync(), _broker.StartAsync());

        var serverConnectionString = _database.GetConnectionString();
        var brokerConnectionString = _broker.GetConnectionString();

        var notificationsConnectionString = new NpgsqlConnectionStringBuilder(serverConnectionString)
        {
            Database = "taskflow_notifications",
        }.ConnectionString;

        // The consumer first: its queue and binding to the event's exchange must exist before anything is published,
        // otherwise RabbitMQ drops a message sent to an exchange with no bound queue.
        NotificationsService = new WebApplicationFactory<Notifications::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Notifications", notificationsConnectionString);
            ConfigureShared(builder, brokerConnectionString);

            // The API runs in memory, so its requests go to the test server instead of a real port.
            builder.ConfigureTestServices(services =>
                services.AddHttpClient<TenantStatusClient>()
                    .ConfigurePrimaryHttpMessageHandler(() => Api.Server.CreateHandler()));

            builder.ConfigureTestServices(services =>
                services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(NotificationsSpans)));
        });

        // Starts the host: applies its migrations (Development) and waits until the bus is connected.
        _ = NotificationsService.Services;

        Api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Database", serverConnectionString);
            builder.UseSetting("ConnectionStrings:Redis", string.Empty);
            ConfigureShared(builder, brokerConnectionString);
        });

        await using var scope = Api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<TenantDbContext>().Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Api is not null)
        {
            await Api.DisposeAsync();
        }

        if (NotificationsService is not null)
        {
            await NotificationsService.DisposeAsync();
        }

        await _broker.DisposeAsync();
        await _database.DisposeAsync();
    }

    private void ConfigureShared(IWebHostBuilder builder, string brokerConnectionString)
    {
        builder.UseSetting("Messaging:Transport", "RabbitMq");
        builder.UseSetting("ConnectionStrings:RabbitMq", brokerConnectionString);

        builder.UseSetting("Jwt:Issuer", JwtIssuer);
        builder.UseSetting("Jwt:Audience", JwtAudience);
        builder.UseSetting("Jwt:Secret", _jwtSecret);

        // Production does not block startup on the broker; here host start waits until the bus is connected and its
        // queues/exchanges are declared, so the test never races the topology setup.
        builder.ConfigureTestServices(services =>
            services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true));
    }
}

internal sealed class SpanCollector : BaseProcessor<Activity>
{
    private readonly ConcurrentQueue<Activity> _spans = new();

    public override void OnEnd(Activity data) => _spans.Enqueue(data);

    public IReadOnlyList<Activity> InTrace(ActivityTraceId traceId) =>
        _spans.Where(span => span.TraceId == traceId).ToList();
}
