using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Common;
using TaskFlow.Application.Features.Projects;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>
/// With Redis down, a committed command still succeeds, and this instance still serves fresh data afterwards.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CacheOutageTests(ApiFactory factory)
{
    [Fact]
    public async Task Create_Returns201_AndTheProjectIsListedOnce()
    {
        await using var host = factory.WithUnreachableRedis();
        using var client = await CreateTenantClientAsync(host);

        Assert.Empty(await GetListAsync(client)); // warms the in-process cache

        await client.CreateProjectAsync("Created without Redis"); // asserts the 201

        Assert.Single(await GetListAsync(client), p => p.Name == "Created without Redis");
    }

    [Fact]
    public async Task Rename_Returns204_AndTheNextReadShowsTheNewName()
    {
        await using var host = factory.WithUnreachableRedis();
        using var client = await CreateTenantClientAsync(host);

        var projectId = await client.CreateProjectAsync("Old name");
        Assert.Equal("Old name", await GetNameAsync(client, projectId)); // warms the in-process cache

        var rename = await client.PutAsJsonAsync($"/api/projects/{projectId}/name", new { name = "New name" }, Ct);

        Assert.Equal(HttpStatusCode.NoContent, rename.StatusCode);
        Assert.Equal("New name", await GetNameAsync(client, projectId));
    }

    private async Task<HttpClient> CreateTenantClientAsync(WebApplicationFactory<Program> host)
    {
        // Without an L2 cache there would be nothing to fail, and these tests would prove nothing.
        Assert.NotNull(host.Services.GetService<IDistributedCache>());

        var tenant = await factory.RegisterTenantAsync("cache-outage");

        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenant.AccessToken);
        return client;
    }

    private static async Task<IReadOnlyList<ProjectSummaryResponse>> GetListAsync(HttpClient client)
    {
        var page = await client.GetFromJsonAsync<PagedResponse<ProjectSummaryResponse>>("/api/projects", Ct);
        Assert.NotNull(page);
        return page.Items;
    }

    private static async Task<string> GetNameAsync(HttpClient client, Guid projectId)
    {
        var details = await client.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);
        Assert.NotNull(details);
        return details.Name;
    }
}
