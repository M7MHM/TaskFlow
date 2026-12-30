using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Domain.Projects;
using TaskFlow.Infrastructure.Persistence;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// Projects and tasks carry PostgreSQL's xmin as a concurrency token: of two saves based on the same read, only the
/// first commits, so a task is completed (and its event published) exactly once.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ConcurrencyTests(ApiFactory factory)
{
    private const int ConcurrentRequests = 10;

    [Fact]
    public async Task CompletingTheSameTaskFromTwoScopes_SecondSaveFails_AndExactlyOneEventIsDelivered()
    {
        var tenant = await factory.RegisterTenantAsync("race-complete");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Race");
        var taskId = await client.AddTaskAsync(projectId, "Completed twice at once");

        await using (var firstScope = factory.Services.CreateAsyncScope())
        await using (var secondScope = factory.Services.CreateAsyncScope())
        {
            var firstDb = EnterTenant(firstScope, tenant.TenantId);
            var secondDb = EnterTenant(secondScope, tenant.TenantId);

            // Both read the task before either saves, so both see it as not Done.
            var firstProject = await LoadProjectAsync(firstDb, projectId);
            var secondProject = await LoadProjectAsync(secondDb, projectId);

            Assert.True(firstProject.CompleteTask(taskId, DateTime.UtcNow).IsSuccess);
            Assert.True(secondProject.CompleteTask(taskId, DateTime.UtcNow).IsSuccess);

            await firstDb.SaveChangesAsync(Ct);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondDb.SaveChangesAsync(Ct));
        }

        await factory.WaitForDeliveredAsync(e => e.TaskId == taskId);
        await factory.WaitForOutboxDrainedAsync(taskId);

        Assert.Single(factory.DeliveredTaskCompletedEvents(), context => context.Message.TaskId == taskId);
    }

    [Fact]
    public async Task ParallelCompleteRequests_ExactlyOneGets204_OthersGet409()
    {
        var tenant = await factory.RegisterTenantAsync("race-http");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Race over HTTP");
        var taskId = await client.AddTaskAsync(projectId, "Everyone completes me");

        var responses = await Task.WhenAll(Enumerable.Range(0, ConcurrentRequests)
            .Select(_ => client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct)));

        // A loser gets 409 whether it read the task as already Done or lost at the save.
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(ConcurrentRequests - 1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Handler_MapsConcurrencyFailure_To409_WithCode()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = CreateHandler(scope);
        var (context, body) = CreateHttpContext(scope);

        var handled = await handler.TryHandleAsync(context, new DbUpdateConcurrencyException("save failed"), Ct);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);

        body.Position = 0;
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: Ct);
        Assert.Equal(409, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Database.ConcurrencyConflict", json.RootElement.GetString("code"));
    }

    [Fact]
    public async Task Handler_IgnoresOtherUpdateFailures()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = CreateHandler(scope);
        var (context, body) = CreateHttpContext(scope);

        var handled = await handler.TryHandleAsync(context, new DbUpdateException("save failed"), Ct);

        Assert.False(handled);
        Assert.Equal(0, body.Length);
    }

    /// <summary>Resolves the tenant context for <paramref name="tenantId"/> the same way the middleware does.</summary>
    private static TenantDbContext EnterTenant(AsyncServiceScope scope, Guid tenantId)
    {
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        return scope.ServiceProvider.GetRequiredService<TenantDbContext>();
    }

    private static Task<Project> LoadProjectAsync(TenantDbContext db, Guid projectId) =>
        db.Projects.Include(p => p.Tasks).SingleAsync(p => p.Id == projectId, Ct);

    private static ConcurrencyExceptionHandler CreateHandler(AsyncServiceScope scope) =>
        new(scope.ServiceProvider.GetRequiredService<IProblemDetailsService>());

    private static (DefaultHttpContext Context, MemoryStream Body) CreateHttpContext(AsyncServiceScope scope)
    {
        var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Response.Body = body;
        return (context, body);
    }
}
