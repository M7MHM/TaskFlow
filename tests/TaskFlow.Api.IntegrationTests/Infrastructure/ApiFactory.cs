using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Application.Features.Tenants;
using TaskFlow.Infrastructure.Persistence;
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

        // Empty => HybridCache runs L1-only (in-memory), so tests never touch a developer's local Redis.
        builder.UseSetting("ConnectionStrings:Redis", string.Empty);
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

        return problem;
    }
}
