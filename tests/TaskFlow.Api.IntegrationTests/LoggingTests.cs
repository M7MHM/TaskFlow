using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Domain.Users;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class LoggingTests(ApiFactory factory)
{
    [Fact]
    public async Task CreatingAProject_LogsTenantAndUser_ButNotTheProjectName()
    {
        using var logs = new CapturingLoggerProvider();
        var tenant = await factory.RegisterTenantAsync("log-project");
        await using var host = CreateHost(logs);
        using var client = CreateClient(host, tenant);
        var name = $"Secret project {Guid.NewGuid():N}";

        var projectId = await client.CreateProjectAsync(name);

        var entry = Assert.Single(logs.Entries, log => log.Message == $"Project {projectId} created");
        AssertScope(tenant, entry);
        Assert.DoesNotContain(logs.Entries, log => log.Message.Contains(name, StringComparison.Ordinal));
    }

    [Fact]
    public async Task CompletingATask_LogsTenantAndUser_ButNotTheTaskTitle()
    {
        using var logs = new CapturingLoggerProvider();
        var tenant = await factory.RegisterTenantAsync("log-task");
        await using var host = CreateHost(logs);
        using var client = CreateClient(host, tenant);
        var title = $"Secret task {Guid.NewGuid():N}";

        var projectId = await client.CreateProjectAsync("Logging");
        var taskId = await client.AddTaskAsync(projectId, title);
        var response = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var entry = Assert.Single(logs.Entries, log => log.Message == $"Task {taskId} completed in project {projectId}");
        AssertScope(tenant, entry);
        Assert.DoesNotContain(logs.Entries, log => log.Message.Contains(title, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnhandledError_LogsTenantAndUser()
    {
        using var logs = new CapturingLoggerProvider();
        var tenant = await factory.RegisterTenantAsync("log-error");
        await using var host = CreateHost(logs, services => services.AddScoped<ICurrentUser, ThrowingCurrentUser>());
        using var client = CreateClient(host, tenant);

        var response = await client.PostAsJsonAsync("/api/projects", new { name = "Never created" }, Ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var entry = Assert.Single(logs.Entries, log => log.Category == typeof(GlobalExceptionHandler).FullName);
        AssertScope(tenant, entry);
    }

    private WebApplicationFactory<Program> CreateHost(
        CapturingLoggerProvider logs,
        Action<IServiceCollection>? configure = null) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILoggerProvider>(logs);
            configure?.Invoke(services);
        }));

    private static HttpClient CreateClient(WebApplicationFactory<Program> host, AuthResponse tenant)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenant.AccessToken);
        return client;
    }

    private static void AssertScope(AuthResponse tenant, CapturedLog entry)
    {
        Assert.Equal(tenant.TenantId.ToString(), entry.Scope["tenant.id"]);
        Assert.Equal(tenant.UserId.ToString(), entry.Scope["user.id"]);
    }

    private sealed class ThrowingCurrentUser : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public Guid UserId => throw new InvalidOperationException("Simulated failure.");

        public UserRole Role => UserRole.Admin;
    }
}
