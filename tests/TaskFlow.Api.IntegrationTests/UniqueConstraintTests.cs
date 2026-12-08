using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class UniqueConstraintTests(ApiFactory factory)
{
    private const int ConcurrentRequests = 10;

    [Fact]
    public async Task Handler_MapsUniqueViolation_To409_WithCode()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = CreateHandler(scope);
        var (context, body) = CreateHttpContext(scope);

        var exception = new DbUpdateException("save failed", new FakeDbException("23505"));

        var handled = await handler.TryHandleAsync(context, exception, Ct);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);

        body.Position = 0;
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: Ct);
        Assert.Equal(409, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(UniqueConstraintExceptionHandler.ErrorCode, json.RootElement.GetString("code"));
    }

    [Fact]
    public async Task Handler_IgnoresOtherDatabaseErrors()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = CreateHandler(scope);
        var (context, body) = CreateHttpContext(scope);

        // 23503 = foreign_key_violation: a database error, but not a uniqueness conflict.
        var exception = new DbUpdateException("save failed", new FakeDbException("23503"));

        var handled = await handler.TryHandleAsync(context, exception, Ct);

        Assert.False(handled);
        Assert.Equal(0, body.Length);
    }

    [Fact]
    public async Task ConcurrentRegistrations_WithSameSlug_ExactlyOneWins_OthersGet409WithCode()
    {
        var slug = ApiFactory.NewRegistration("race").Slug;
        using var client = factory.CreateClient();

        // Different emails, same slug: only the slug can collide.
        var requests = Enumerable.Range(0, ConcurrentRequests)
            .Select(_ => ApiFactory.NewRegistration("race") with { Slug = slug })
            .Select(command => client.PostAsJsonAsync("/api/auth/register-tenant", command, Ct));

        var responses = await Task.WhenAll(requests);

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);

        foreach (var conflict in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

            var code = (await ApiFactory.ReadProblemAsync(conflict)).GetString("code");
            Assert.Contains(code, new[] { "Tenant.SlugAlreadyTaken", UniqueConstraintExceptionHandler.ErrorCode });
        }
    }

    private static UniqueConstraintExceptionHandler CreateHandler(AsyncServiceScope scope) =>
        new(scope.ServiceProvider.GetRequiredService<IProblemDetailsService>());

    private static (DefaultHttpContext Context, MemoryStream Body) CreateHttpContext(AsyncServiceScope scope)
    {
        var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Response.Body = body;
        return (context, body);
    }

    private sealed class FakeDbException(string sqlState) : DbException("Simulated database error.")
    {
        public override string? SqlState => sqlState;
    }
}
