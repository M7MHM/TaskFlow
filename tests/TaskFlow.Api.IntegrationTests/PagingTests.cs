using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Common;
using TaskFlow.Application.Features.Projects;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class PagingTests(ApiFactory factory)
{
    [Fact]
    public async Task List_IsPaged_NewestFirst_WithTotalCount()
    {
        var tenant = await factory.RegisterTenantAsync("paging");
        using var client = factory.CreateClient(tenant.AccessToken);

        var oldest = await client.CreateProjectAsync("Oldest");
        var middle = await client.CreateProjectAsync("Middle");
        var newest = await client.CreateProjectAsync("Newest");

        var first = await GetPageAsync(client, page: 1, pageSize: 2);
        var second = await GetPageAsync(client, page: 2, pageSize: 2);

        Assert.Equal([newest, middle], first.Items.Select(p => p.Id));
        Assert.Equal((1, 2, 3), (first.Page, first.PageSize, first.TotalCount));

        Assert.Equal([oldest], second.Items.Select(p => p.Id));
        Assert.Equal((2, 2, 3), (second.Page, second.PageSize, second.TotalCount));
    }

    [Fact]
    public async Task Defaults_ArePageOne_OfTwenty()
    {
        var tenant = await factory.RegisterTenantAsync("paging");
        using var client = factory.CreateClient(tenant.AccessToken);

        var page = await client.GetFromJsonAsync<PagedResponse<ProjectSummaryResponse>>("/api/projects", Ct);

        Assert.NotNull(page);
        Assert.Equal((1, 20, 0), (page.Page, page.PageSize, page.TotalCount));
        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task EachPage_IsCachedSeparately_AndAllPagesAreInvalidatedTogether()
    {
        var tenant = await factory.RegisterTenantAsync("paging");
        using var client = factory.CreateClient(tenant.AccessToken);

        var first = await client.CreateProjectAsync("First");
        var second = await client.CreateProjectAsync("Second");

        // Warm two different pages: they must not share one cache entry.
        Assert.Equal([second], (await GetPageAsync(client, 1, 1)).Items.Select(p => p.Id));
        Assert.Equal([first], (await GetPageAsync(client, 2, 1)).Items.Select(p => p.Id));

        var third = await client.CreateProjectAsync("Third");

        // One command invalidates every cached page (they share the "projects" tag).
        var page1 = await GetPageAsync(client, 1, 1);
        var page2 = await GetPageAsync(client, 2, 1);
        Assert.Equal([third], page1.Items.Select(p => p.Id));
        Assert.Equal([second], page2.Items.Select(p => p.Id));
        Assert.Equal(3, page2.TotalCount);
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("page=-1")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=10001")]
    [InlineData("page=21474838&pageSize=100")] // (page - 1) * pageSize would overflow int
    public async Task InvalidPaging_Returns400(string query)
    {
        var tenant = await factory.RegisterTenantAsync("paging");
        using var client = factory.CreateClient(tenant.AccessToken);

        var response = await client.GetAsync($"/api/projects?{query}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ApiFactory.ReadProblemAsync(response);
        Assert.True(problem.TryGetProperty("errors", out _), "Expected a ValidationProblemDetails with 'errors'.");
    }

    [Fact]
    public async Task LargestAllowedPage_Returns200_WithNoItems()
    {
        var tenant = await factory.RegisterTenantAsync("paging");
        using var client = factory.CreateClient(tenant.AccessToken);

        await client.CreateProjectAsync("Only on the first page");

        var page = await GetPageAsync(client, page: 10_000, pageSize: 100); // throws unless 2xx

        Assert.Empty(page.Items);
        Assert.Equal(1, page.TotalCount);
    }

    private static async Task<PagedResponse<ProjectSummaryResponse>> GetPageAsync(HttpClient client, int page, int pageSize)
    {
        var result = await client.GetFromJsonAsync<PagedResponse<ProjectSummaryResponse>>(
            $"/api/projects?page={page}&pageSize={pageSize}",
            Ct);

        Assert.NotNull(result);
        return result;
    }
}
