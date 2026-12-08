using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ValidationTests(ApiFactory factory)
{
    [Fact]
    public async Task CreateProject_WithEmptyName_Returns400_WithErrorsObject()
    {
        var tenant = await factory.RegisterTenantAsync("validation");
        using var client = factory.CreateClient(tenant.AccessToken);

        var response = await client.PostAsJsonAsync("/api/projects", new { name = "" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await ApiFactory.ReadProblemAsync(response);
        Assert.True(problem.TryGetProperty("errors", out var errors), "ValidationProblemDetails has no 'errors'.");
        Assert.Equal(JsonValueKind.Object, errors.ValueKind);
        Assert.NotEmpty(errors.EnumerateObject());
    }
}
