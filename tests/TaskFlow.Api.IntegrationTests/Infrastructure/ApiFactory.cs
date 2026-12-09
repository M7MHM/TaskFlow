using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using MassTransit;
using MassTransit.EntityFrameworkCoreIntegration;
using MassTransit.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Application.Features.Tenants;
using TaskFlow.Contracts;
using TaskFlow.Infrastructure.Messaging;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace TaskFlow.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API in memory against a throwaway PostgreSQL container.
/// One instance is shared by every test class through <see cref="ApiCollection"/>,
/// so the container starts and the migrations run exactly once per test run.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string DefaultPassword = "Str0ng-Passw0rd!";

    private const string ProblemJsonMediaType = "application/problem+json";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17").Build();

    // appsettings.json carries no signing secret, so the test host gets its own: random per test run, never committed.
    private readonly string _jwtSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();

        // Touching Services builds the host, which runs ConfigureWebHost with the container already up.
        using var scope = Services.CreateScope();

        // Fail fast if the Redis override did not take effect: tests must run on the memory-only cache.
        if (scope.ServiceProvider.GetService<IDistributedCache>() is { } distributedCache)
        {
            throw new InvalidOperationException(
                $"Tests expect a memory-only HybridCache, but an L2 cache is registered: {distributedCache.GetType().Name}.");
        }

        await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<TenantDbContext>().Database.MigrateAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // UseSetting (not ConfigureAppConfiguration) so the value is visible while Program.cs is still
        // registering services: AddInfrastructure reads the connection string eagerly.
        builder.UseSetting("ConnectionStrings:Database", _database.GetConnectionString());

        builder.UseSetting("Jwt:Secret", _jwtSecret);

        // Every test client shares one "IP" in TestServer, and the suite registers far more tenants than the production
        // limit allows per minute. RateLimitingTests proves the limit on a host of its own with a low value.
        builder.UseSetting("RateLimiting:Auth:PermitLimit", "1000000");

        // Empty => HybridCache runs L1-only (in-memory), so tests never touch a developer's local Redis.
        builder.UseSetting("ConnectionStrings:Redis", string.Empty);

        // No broker: the bus runs on MassTransit's in-memory transport (a real RabbitMQ is covered by the end-to-end tests).
        builder.UseSetting(MessagingRegistration.TransportKey, nameof(MessagingTransport.InMemory));

        builder.ConfigureTestServices(services =>
        {
            // The harness replaces the app's bus with an in-memory one and records everything that flows through it.
            // It also removes the scoped bus-context registration that the bus outbox had replaced, so the outbox is
            // re-applied here exactly as production configures it: tests publish through the real transactional outbox.
            services.AddMassTransitTestHarness(bus =>
            {
                bus.AddTenantDbContextOutbox();

                // Receives what the outbox actually DELIVERED to the bus (see DeliveredTaskCompletedEvents).
                bus.AddConsumer<TaskCompletedProbeConsumer>();
            });

            // One harness lives for the whole test run (shared factory), far longer than its per-test defaults.
            services.Configure<TestHarnessOptions>(options =>
            {
                options.TestTimeout = TimeSpan.FromHours(1);
                options.TestInactivityTimeout = TimeSpan.FromHours(1);
            });
        });
    }

    /// <summary>
    /// Snapshot of every <see cref="TaskCompletedIntegrationEvent"/> the outbox has delivered to the bus so far.
    /// </summary>
    /// <remarks>
    /// Read from what the probe consumer RECEIVED, not from the harness's "published" list. With the bus outbox the
    /// typed publish never reaches the harness's publish observer: staging writes a row, and the delivery service later
    /// forwards the stored, already-serialized body with a raw Send (the harness only sees an untyped "sent" message).
    /// Receiving the typed event is also the strongest proof: it really left through the outbox and is consumable.
    /// </remarks>
    public IReadOnlyList<ConsumeContext<TaskCompletedIntegrationEvent>> DeliveredTaskCompletedEvents()
    {
        // An already-cancelled token makes the harness return what it has recorded without waiting for more.
        using var snapshot = new CancellationTokenSource();
        snapshot.Cancel();

        return Services.GetRequiredService<ITestHarness>().Consumed
            .Select<TaskCompletedIntegrationEvent>(snapshot.Token)
            .Select(received => received.Context)
            .ToList();
    }

    /// <summary>Waits until at least one delivered event matches <paramref name="predicate"/> and returns the matches.</summary>
    public async Task<IReadOnlyList<ConsumeContext<TaskCompletedIntegrationEvent>>> WaitForDeliveredAsync(
        Func<TaskCompletedIntegrationEvent, bool> predicate,
        TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));

        while (true)
        {
            var matches = DeliveredTaskCompletedEvents().Where(context => predicate(context.Message)).ToList();
            if (matches.Count > 0)
            {
                return matches;
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException("No matching TaskCompletedIntegrationEvent was delivered in time.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Waits until the outbox holds no more rows mentioning <paramref name="taskId"/> (the delivery service removes rows
    /// once sent), then lets the in-memory consumer catch up, so a following count of delivered events is final.
    /// </summary>
    public async Task WaitForOutboxDrainedAsync(Guid taskId)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);

        while (await CountOutboxMessagesAsync(taskId) > 0)
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException($"Outbox rows for task {taskId} were not delivered in time.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken);
    }

    /// <summary>Counts committed outbox rows whose serialized message mentions <paramref name="taskId"/>.</summary>
    public async Task<int> CountOutboxMessagesAsync(Guid taskId)
    {
        await using var scope = Services.CreateAsyncScope();

        // No tenant is resolved in this scope: the outbox tables have no tenant filter (they hold no tenant data).
        return await scope.ServiceProvider.GetRequiredService<TenantDbContext>()
            .Set<OutboxMessage>()
            .CountAsync(message => message.Body.Contains(taskId.ToString()), TestContext.Current.CancellationToken);
    }

    /// <summary>Builds a registration whose slug and admin email are unique across the whole test run.</summary>
    public static RegisterTenantCommand NewRegistration(string slugPrefix = "tenant")
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];

        return new RegisterTenantCommand(
            CompanyName: $"Company {suffix}",
            Slug: $"{slugPrefix}-{suffix}",
            AdminFullName: "Test Admin",
            AdminEmail: $"admin-{suffix}@{slugPrefix}.test",
            AdminPassword: DefaultPassword);
    }

    /// <summary>Registers a brand-new tenant (with its admin user) and returns the admin's auth response.</summary>
    public async Task<AuthResponse> RegisterTenantAsync(string slugPrefix = "tenant")
    {
        using var client = CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register-tenant",
            NewRegistration(slugPrefix),
            TestContext.Current.CancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            throw new InvalidOperationException(
                $"Tenant registration failed with {(int)response.StatusCode}: {body}");
        }

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(TestContext.Current.CancellationToken);
        return auth ?? throw new InvalidOperationException("Tenant registration returned an empty body.");
    }

    /// <summary>
    /// Builds a token with the app's real signing key, issuer and audience, so only the claims decide what happens.
    /// <paramref name="tenantId"/> null leaves the tenant_id claim out; <paramref name="subject"/> null uses a new id;
    /// <paramref name="role"/> null leaves the role claim out.
    /// </summary>
    public string CreateToken(string? tenantId, string? subject = null, string? role = "Admin")
    {
        var jwt = Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var now = DateTime.UtcNow;

        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = subject ?? Guid.NewGuid().ToString(),
            [JwtRegisteredClaimNames.Email] = "ghost@nowhere.test",
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
        };

        if (role is not null)
        {
            claims[CustomClaims.Role] = role;
        }

        if (tenantId is not null)
        {
            claims[CustomClaims.TenantId] = tenantId;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(5),
            SigningCredentials = new SigningCredentials(jwt.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
            Claims = claims,
        });
    }

    /// <summary>Creates a client that sends <paramref name="accessToken"/> as a Bearer token on every request.</summary>
    public HttpClient CreateClient(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>
    /// Asserts the response carries a ProblemDetails body (application/problem+json) whose status matches the
    /// HTTP status code, and returns its JSON root for further assertions (code, errors, ...).
    /// </summary>
    public static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal(ProblemJsonMediaType, response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        Assert.Equal(JsonValueKind.Object, problem.ValueKind);
        Assert.True(problem.TryGetProperty("status", out var status), "ProblemDetails body has no 'status'.");
        Assert.Equal((int)response.StatusCode, status.GetInt32());

        // Every problem, whichever component wrote it, must be traceable to the server logs.
        Assert.True(problem.TryGetProperty("traceId", out var traceId), "ProblemDetails body has no 'traceId'.");
        Assert.False(string.IsNullOrWhiteSpace(traceId.GetString()), "ProblemDetails 'traceId' is empty.");

        return problem;
    }
}
