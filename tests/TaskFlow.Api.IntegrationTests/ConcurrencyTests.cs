using System.Net;
using System.Net.Http.Json;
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

    [Theory]
    [InlineData("add")]
    [InlineData("start")]
    [InlineData("complete")]
    public async Task TaskChangeOverlappingAnArchive_ExactlyOneWins_TheOtherGets409(string change)
    {
        var tenant = await factory.RegisterTenantAsync("race-archive");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Archived meanwhile");
        var taskId = await client.AddTaskAsync(projectId, "Existing task");
        var before = await GetProjectAsync(client, projectId);

        Task<HttpResponseMessage> taskChange;
        Task<HttpResponseMessage> archive;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TenantDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);

            // Reads still pass but writes wait, so both requests have seen an active project before either one saves.
            await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Projects" WHERE "Id" = {projectId} FOR UPDATE""", Ct);
            await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Tasks" WHERE "ProjectId" = {projectId} FOR UPDATE""", Ct);

            taskChange = change == "add"
                ? client.PostAsJsonAsync($"/api/projects/{projectId}/tasks", new { title = "Too late", priority = "Low" }, Ct)
                : client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/{change}", content: null, Ct);
            archive = client.PostAsync($"/api/projects/{projectId}/archive", content: null, Ct);

            await WaitForBlockedWritesAsync(expected: 2);
            await transaction.CommitAsync(Ct);
        }

        var responses = await Task.WhenAll(taskChange, archive);

        Assert.Single(responses, r => r.IsSuccessStatusCode);
        var loser = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("Database.ConcurrencyConflict", (await ApiFactory.ReadProblemAsync(loser)).GetString("code"));

        var archiveWon = (await archive).IsSuccessStatusCode;
        var after = await GetProjectAsync(client, projectId);
        Assert.Equal(archiveWon, after.GetProperty("isArchived").GetBoolean());
        Assert.Equal(archiveWon, after.GetProperty("tasks").GetRawText() == before.GetProperty("tasks").GetRawText());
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

    private static Task<JsonElement> GetProjectAsync(HttpClient client, Guid projectId) =>
        client.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}", Ct);

    private async Task WaitForBlockedWritesAsync(int expected)
    {
        // Its own connection: PostgreSQL freezes pg_stat_activity for the rest of a transaction that has read it.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TenantDbContext>();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);

        while (await db.Database.SqlQueryRaw<int>(
                   """
                   SELECT count(*)::int AS "Value" FROM pg_stat_activity
                   WHERE wait_event_type = 'Lock' AND query ~ '"(Projects|Tasks)"'
                   """).SingleAsync(Ct) < expected)
        {
            Assert.True(DateTime.UtcNow < deadline, $"{expected} writes did not block on the locked rows in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }
    }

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
