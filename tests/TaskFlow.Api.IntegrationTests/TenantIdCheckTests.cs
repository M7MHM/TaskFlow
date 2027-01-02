using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Infrastructure.Persistence;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class TenantIdCheckTests(ApiFactory factory)
{
    [Fact]
    public Task Project_WithAnEmptyTenantId_IsRejectedByTheDatabase() =>
        AssertRejectedAsync(
            $"""
            INSERT INTO "Projects" ("Id", "Name", "CreatedByUserId", "CreatedAtUtc", "IsArchived", "TenantId")
            VALUES ({Guid.NewGuid()}, {"Ownerless"}, {Guid.NewGuid()}, {DateTime.UtcNow}, {false}, {Guid.Empty})
            """,
            "CK_Projects_TenantId_NotEmpty");

    [Fact]
    public Task Task_WithAnEmptyTenantId_IsRejectedByTheDatabase() =>
        AssertRejectedAsync(
            $"""
            INSERT INTO "Tasks" ("Id", "ProjectId", "Title", "Status", "Priority", "CreatedAtUtc", "TenantId")
            VALUES ({Guid.NewGuid()}, {Guid.NewGuid()}, {"Ownerless"}, {"Todo"}, {"Medium"}, {DateTime.UtcNow}, {Guid.Empty})
            """,
            "CK_Tasks_TenantId_NotEmpty");

    private async Task AssertRejectedAsync(FormattableString insert, string expectedConstraint)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TenantDbContext>();

        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync(insert, Ct));

        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState); // 23514
        Assert.Equal(expectedConstraint, ex.ConstraintName);
    }
}
