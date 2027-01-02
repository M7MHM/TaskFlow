using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using MassTransit;
using MassTransit.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using TaskFlow.Contracts;
using TaskFlow.Notifications.Messaging;
using TaskFlow.Notifications.Persistence;
using TaskFlow.Notifications.Security;
using Testcontainers.PostgreSql;

namespace TaskFlow.Notifications.Tests.Infrastructure;

/// <summary>
/// Hosts the real Notifications service in memory against a throwaway PostgreSQL container, with the MassTransit
/// test harness (in-memory transport) in place of RabbitMQ. The service runs as Development, so it applies its own
/// migrations at startup exactly as it does locally.
/// </summary>
public sealed class NotificationsFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17").Build();

    // appsettings.json carries no signing secret, so the test host gets its own: random per test run, never committed.
    private readonly string _jwtSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public ITestHarness Harness => Services.GetRequiredService<ITestHarness>();

    private ReceiveRecorder Receives => Services.GetRequiredService<ReceiveRecorder>();

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();

        // Builds and starts the host (migrations run at startup, the bus starts).
        _ = Services;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Database-per-service: its own database on the shared server, like the local docker-compose setup.
        var connectionString = new NpgsqlConnectionStringBuilder(_database.GetConnectionString())
        {
            Database = "taskflow_notifications",
        }.ConnectionString;

        builder.UseSetting("ConnectionStrings:Notifications", connectionString);
        builder.UseSetting(MessagingRegistration.TransportKey, nameof(MessagingTransport.InMemory));
        builder.UseSetting("Jwt:Secret", _jwtSecret);

        builder.ConfigureTestServices(services =>
        {
            // Swaps the bus for the in-memory test harness. The service's own registrations (consumer, its definition
            // with retry + EF inbox, the EF outbox options) are kept, so messages go through the production pipeline.
            services.AddMassTransitTestHarness();
            services.AddSingleton<ReceiveRecorder>();
            services.StubTenantStatus(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
            services.AddReceiveObserver(provider => provider.GetRequiredService<ReceiveRecorder>());

            // One harness lives for the whole test run (shared factory), far longer than its per-test defaults.
            services.Configure<TestHarnessOptions>(options =>
            {
                options.TestTimeout = TimeSpan.FromHours(1);
                options.TestInactivityTimeout = TimeSpan.FromHours(1);
            });
        });
    }

    public static TaskCompletedIntegrationEvent NewEvent(Guid tenantId, string title = "Ship it") =>
        new(
            EventId: Guid.CreateVersion7(),
            TenantId: tenantId,
            ProjectId: Guid.NewGuid(),
            TaskId: Guid.NewGuid(),
            Title: title,
            CompletedAtUtc: DateTime.UtcNow);

    /// <summary>
    /// Publishes <paramref name="integrationEvent"/> with the given transport message id (the API uses the EventId) and
    /// waits until the receive endpoint has completely finished that delivery (committed, or faulted after retries).
    /// </summary>
    public async Task PublishAndWaitAsync(TaskCompletedIntegrationEvent integrationEvent, Guid messageId)
    {
        var finishedBefore = Receives.Finished(messageId);

        await Harness.Bus.Publish(integrationEvent, context => context.MessageId = messageId, TestContext.Current.CancellationToken);

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (Receives.Finished(messageId) <= finishedBefore)
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException($"Message {messageId} was not handled in time.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// How many deliveries of <paramref name="messageId"/> were acknowledged as consumed (handled, or recognized by the
    /// inbox as already handled), as opposed to faulted.
    /// </summary>
    public int Acknowledged(Guid messageId) => Receives.Acknowledged(messageId);

    /// <summary>How many times consuming <paramref name="messageId"/> threw.</summary>
    public int Faults(Guid messageId) => Receives.Faults(messageId);

    public async Task<List<Notification>> NotificationsForEventAsync(Guid eventId)
    {
        await using var scope = Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>()
            .Notifications
            .AsNoTracking()
            .Where(n => n.EventId == eventId)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Creates an access token like the TaskFlow API issues (same issuer, audience, key and claim names).
    /// <paramref name="tenantClaim"/> null leaves the tenant_id claim out.
    /// </summary>
    public string CreateToken(string? tenantClaim, string? signingSecret = null)
    {
        var jwt = Services.GetRequiredService<IOptions<JwtSettings>>().Value;

        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = Guid.NewGuid().ToString(),
            ["role"] = "Member",
        };

        if (tenantClaim is not null)
        {
            claims[AuthenticationExtensions.TenantIdClaim] = tenantClaim;
        }

        var key = signingSecret is null
            ? jwt.CreateSigningKey()
            : new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(signingSecret));

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Claims = claims,
            Expires = DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });
    }

    public HttpClient CreateClient(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }
}
