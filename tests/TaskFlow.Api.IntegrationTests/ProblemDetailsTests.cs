using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TaskFlow.Api.Infrastructure;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Domain.Common;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>The shape every error response shares: human title, specific detail, machine code, traceId.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProblemDetailsTests(ApiFactory factory)
{
    [Fact]
    public async Task ResultError_HasHumanTitle_DescriptionAsDetail_CodeAndTraceId()
    {
        var tenant = await factory.RegisterTenantAsync("problem");
        using var client = factory.CreateClient(tenant.AccessToken);

        var response = await client.GetAsync($"/api/projects/{Guid.NewGuid()}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await ApiFactory.ReadProblemAsync(response); // also asserts the traceId
        Assert.Equal("Not found", problem.GetString("title"));
        Assert.Equal("Project.NotFound", problem.GetString("code"));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetString("detail")));
        Assert.NotEqual(problem.GetString("code"), problem.GetString("title"));
    }

    [Fact]
    public async Task DomainException_Is500_WithGenericDetail_AndInvariantCode()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = new DomainExceptionHandler(
            scope.ServiceProvider.GetRequiredService<IProblemDetailsService>(),
            NullLogger<DomainExceptionHandler>.Instance);

        var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Response.Body = body;

        var handled = await handler.TryHandleAsync(context, new DomainException("Secret invariant text."), Ct);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);

        body.Position = 0;
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: Ct);
        var root = json.RootElement;
        Assert.Equal(DomainExceptionHandler.ErrorCode, root.GetString("code"));
        Assert.Equal("Server error", root.GetString("title"));
        Assert.DoesNotContain("Secret invariant text.", root.GetRawText(), StringComparison.Ordinal);
        Assert.True(root.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task DomainExceptionHandler_IgnoresOtherExceptions()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = new DomainExceptionHandler(
            scope.ServiceProvider.GetRequiredService<IProblemDetailsService>(),
            NullLogger<DomainExceptionHandler>.Instance);
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        Assert.False(await handler.TryHandleAsync(context, new InvalidOperationException("other"), Ct));
    }
}
