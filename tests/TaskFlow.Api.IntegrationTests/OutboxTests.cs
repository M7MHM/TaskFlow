using System.Net;
using System.Net.Http.Json;
using MassTransit.EntityFrameworkCoreIntegration;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Contracts;
using TaskFlow.Infrastructure.Persistence;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// Completing a task publishes <see cref="TaskCompletedIntegrationEvent"/> through the transactional outbox: the outbox
/// row is written in the same database transaction as the task change, so the event is delivered if and only if the
/// change is committed.
/// </summary>
/// <remarks>
/// "Delivered" means received from the bus by a probe subscriber (see <see cref="ApiFactory.DeliveredTaskCompletedEvents"/>).
/// To prove that NOTHING was delivered for an operation, each negative test then completes a "sentinel" task of the same
/// tenant and waits for its event: once a later commit has gone through the outbox, an earlier one would have too.
/// </remarks>
[Collection(ApiCollection.Name)]
public sealed class OutboxTests(ApiFactory factory)
{
    [Fact]
    public async Task CompletingATask_DeliversExactlyOneEvent_WithTheCompletingTenantAndTaskData()
    {
        var tenant = await factory.RegisterTenantAsync("outbox");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Outbox project");
        var taskId = await client.AddTaskAsync(projectId, "Write release notes");
        var before = DateTime.UtcNow;

        await CompleteAsync(client, projectId, taskId, HttpStatusCode.NoContent);

        await factory.WaitForDeliveredAsync(e => e.TaskId == taskId);
        await factory.WaitForOutboxDrainedAsync(taskId);

        var delivered = Assert.Single(factory.DeliveredTaskCompletedEvents(), context => context.Message.TaskId == taskId);
        var message = delivered.Message;

        Assert.Equal(tenant.TenantId, message.TenantId);
        Assert.Equal(projectId, message.ProjectId);
        Assert.Equal(taskId, message.TaskId);
        Assert.Equal("Write release notes", message.Title);
        Assert.Equal(7, message.EventId.Version);
        Assert.InRange(message.CompletedAtUtc, before.AddSeconds(-5), DateTime.UtcNow.AddSeconds(5));

        // The event id doubles as the transport message id, which consumers deduplicate on.
        Assert.Equal(message.EventId, delivered.MessageId);
    }

    [Fact]
    public async Task CompletingATask_WritesTheOutboxRowInTheSameTransaction_AndARollbackDiscardsBoth()
    {
        var tenant = await factory.RegisterTenantAsync("outbox-tx");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Atomicity");
        var taskId = await client.AddTaskAsync(projectId, "Rolled back");
        var sentinelId = await client.AddTaskAsync(projectId, "Sentinel");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant.TenantId);
            var db = scope.ServiceProvider.GetRequiredService<TenantDbContext>();

            // The command handler saves through the same scoped TenantDbContext, so its SaveChanges joins this transaction.
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);

            var result = await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new CompleteTaskCommand(projectId, taskId), Ct);
            Assert.True(result.IsSuccess);

            // Inside the still-open transaction: the task change AND its outbox row are both there...
            var task = await db.Tasks.AsNoTracking().SingleAsync(t => t.Id == taskId, Ct);
            Assert.NotNull(task.CompletedAtUtc);

            var outboxRow = await db.Set<OutboxMessage>()
                .AsNoTracking()
                .SingleAsync(m => m.Body.Contains(taskId.ToString()), Ct);
            Assert.Contains(nameof(TaskCompletedIntegrationEvent), outboxRow.MessageType, StringComparison.Ordinal);

            // ...and rolling it back removes both together.
            await transaction.RollbackAsync(Ct);
        }

        Assert.Equal(0, await factory.CountOutboxMessagesAsync(taskId));

        var details = await client.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);
        Assert.NotNull(details);
        Assert.Equal("Todo", Assert.Single(details.Tasks, t => t.Id == taskId).Status);

        await AssertOnlySentinelDeliveredAsync(client, tenant.TenantId, projectId, sentinelId);
    }

    [Fact]
    public async Task CompletingAnAlreadyCompletedTask_Returns409_AndDeliversNoSecondEvent()
    {
        var tenant = await factory.RegisterTenantAsync("outbox-409");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Twice");
        var taskId = await client.AddTaskAsync(projectId, "Complete me twice");
        var sentinelId = await client.AddTaskAsync(projectId, "Sentinel");

        await CompleteAsync(client, projectId, taskId, HttpStatusCode.NoContent);
        await factory.WaitForDeliveredAsync(e => e.TaskId == taskId);

        await CompleteAsync(client, projectId, taskId, HttpStatusCode.Conflict);

        await CompleteAsync(client, projectId, sentinelId, HttpStatusCode.NoContent);
        await factory.WaitForDeliveredAsync(e => e.TaskId == sentinelId);
        await factory.WaitForOutboxDrainedAsync(sentinelId);

        Assert.Single(factory.DeliveredTaskCompletedEvents(), context => context.Message.TaskId == taskId);
    }

    [Fact]
    public async Task CrossTenantCompletion_IsBlocked_AndDeliversNothing()
    {
        var tenantA = await factory.RegisterTenantAsync("outbox-a");
        var tenantB = await factory.RegisterTenantAsync("outbox-b");
        using var clientA = factory.CreateClient(tenantA.AccessToken);

        var projectId = await clientA.CreateProjectAsync("Owned by A");
        var taskId = await clientA.AddTaskAsync(projectId, "Only A may complete this");
        var sentinelId = await clientA.AddTaskAsync(projectId, "Sentinel");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            // Tenant B's request context, reaching A's project by bypassing the query filter.
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantB.TenantId);
            var db = scope.ServiceProvider.GetRequiredService<TenantDbContext>();

            var project = await db.Projects
                .IgnoreQueryFilters()
                .Include(p => p.Tasks)
                .SingleAsync(p => p.Id == projectId, Ct);

            // Raises TaskCompletedDomainEvent: its handler stages an outbox row in this save before the tenant guard runs.
            Assert.True(project.CompleteTask(taskId, DateTime.UtcNow).IsSuccess);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
            Assert.Equal("Cross-tenant write blocked.", ex.Message);
        }

        Assert.Equal(0, await factory.CountOutboxMessagesAsync(taskId));

        var details = await clientA.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);
        Assert.NotNull(details);
        Assert.Equal("Todo", Assert.Single(details.Tasks, t => t.Id == taskId).Status);

        await AssertOnlySentinelDeliveredAsync(clientA, tenantA.TenantId, projectId, sentinelId);
        Assert.DoesNotContain(factory.DeliveredTaskCompletedEvents(), context => context.Message.TenantId == tenantB.TenantId);
    }

    [Fact]
    public async Task StartingATask_DeliversNothing()
    {
        var tenant = await factory.RegisterTenantAsync("outbox-start");
        using var client = factory.CreateClient(tenant.AccessToken);

        var projectId = await client.CreateProjectAsync("Start only");
        var taskId = await client.AddTaskAsync(projectId, "Just started");
        var sentinelId = await client.AddTaskAsync(projectId, "Sentinel");

        var start = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/start", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, start.StatusCode);

        await AssertOnlySentinelDeliveredAsync(client, tenant.TenantId, projectId, sentinelId);
    }

    private static async Task CompleteAsync(HttpClient client, Guid projectId, Guid taskId, HttpStatusCode expected)
    {
        var response = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct);
        Assert.Equal(expected, response.StatusCode);
    }

    /// <summary>
    /// Completes the sentinel task, waits until its event has gone all the way through the outbox, then asserts it is
    /// the ONLY event ever delivered for <paramref name="tenantId"/>.
    /// </summary>
    private async Task AssertOnlySentinelDeliveredAsync(HttpClient client, Guid tenantId, Guid projectId, Guid sentinelId)
    {
        await CompleteAsync(client, projectId, sentinelId, HttpStatusCode.NoContent);
        await factory.WaitForDeliveredAsync(e => e.TaskId == sentinelId);
        await factory.WaitForOutboxDrainedAsync(sentinelId);

        var delivered = factory.DeliveredTaskCompletedEvents()
            .Where(context => context.Message.TenantId == tenantId)
            .ToList();

        Assert.Equal(sentinelId, Assert.Single(delivered).Message.TaskId);
    }
}
