using System.Net;
using System.Net.Http.Json;
using TaskFlow.Api.Controllers;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Common;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Application.Features.Projects;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class RbacTests(ApiFactory factory)
{
    private const string MemberPassword = "Member-Passw0rd!";

    [Fact]
    public async Task AdminAddsMember_Returns201_AndMemberLogsInWithMemberRole()
    {
        var admin = await factory.RegisterTenantAsync("rbac");
        using var adminClient = factory.CreateClient(admin.AccessToken);
        var email = NewEmail();

        var add = await adminClient.PostAsJsonAsync(
            "/api/users",
            new { fullName = "Mia Member", email, password = MemberPassword },
            Ct);

        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        var created = await add.Content.ReadFromJsonAsync<IdResponse>(Ct);
        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.Id);

        var member = await LoginAsync(email, MemberPassword);

        Assert.Equal("Member", member.Role);
        Assert.Equal(created.Id, member.UserId);
        Assert.Equal(admin.TenantId, member.TenantId);
    }

    [Fact]
    public async Task Member_CanCreateProject_AndAddAndCompleteTasks()
    {
        var admin = await factory.RegisterTenantAsync("rbac");
        var member = await AddMemberAndLoginAsync(admin);
        using var client = factory.CreateClient(member.AccessToken);

        var projectId = await client.CreateProjectAsync("Member's project"); // asserts 201
        var taskId = await client.AddTaskAsync(projectId, "Member's task"); // asserts 201

        var start = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/start", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, start.StatusCode);

        var complete = await client.PostAsync($"/api/projects/{projectId}/tasks/{taskId}/complete", content: null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, complete.StatusCode);

        var details = await client.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);
        Assert.NotNull(details);
        Assert.Equal("Done", Assert.Single(details.Tasks).Status);
    }

    [Fact]
    public async Task Member_ArchivingAProject_Returns403_WithProblemDetails()
    {
        var admin = await factory.RegisterTenantAsync("rbac");
        var member = await AddMemberAndLoginAsync(admin);
        using var client = factory.CreateClient(member.AccessToken);

        var projectId = await client.CreateProjectAsync("Not yours to archive");

        var archive = await client.PostAsync($"/api/projects/{projectId}/archive", content: null, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, archive.StatusCode);
        await ApiFactory.ReadProblemAsync(archive);

        // And the project really was not archived.
        var details = await client.GetFromJsonAsync<ProjectDetailsResponse>($"/api/projects/{projectId}", Ct);
        Assert.NotNull(details);
        Assert.False(details.IsArchived);
    }

    [Fact]
    public async Task Member_AddingAUser_Returns403()
    {
        var admin = await factory.RegisterTenantAsync("rbac");
        var member = await AddMemberAndLoginAsync(admin);
        using var client = factory.CreateClient(member.AccessToken);

        var add = await client.PostAsJsonAsync(
            "/api/users",
            new { fullName = "Sneaky Recruit", email = NewEmail(), password = MemberPassword },
            Ct);

        Assert.Equal(HttpStatusCode.Forbidden, add.StatusCode);
        await ApiFactory.ReadProblemAsync(add);
    }

    [Fact]
    public async Task MemberOfTenantA_CannotSeeTenantBProjects()
    {
        var adminA = await factory.RegisterTenantAsync("rbac-a");
        var adminB = await factory.RegisterTenantAsync("rbac-b");
        var memberA = await AddMemberAndLoginAsync(adminA);

        using var clientB = factory.CreateClient(adminB.AccessToken);
        var projectB = await clientB.CreateProjectAsync("Tenant B project");

        using var memberClient = factory.CreateClient(memberA.AccessToken);

        var list = (await memberClient.GetFromJsonAsync<PagedResponse<ProjectSummaryResponse>>("/api/projects", Ct))?.Items;
        Assert.NotNull(list);
        Assert.Empty(list);

        var byId = await memberClient.GetAsync($"/api/projects/{projectB}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, byId.StatusCode);
        Assert.Equal("Project.NotFound", (await ApiFactory.ReadProblemAsync(byId)).GetString("code"));
    }

    private static string NewEmail() => $"member-{Guid.NewGuid():N}@rbac.test";

    private async Task<AuthResponse> AddMemberAndLoginAsync(AuthResponse admin)
    {
        using var adminClient = factory.CreateClient(admin.AccessToken);
        var email = NewEmail();

        var add = await adminClient.PostAsJsonAsync(
            "/api/users",
            new { fullName = "Test Member", email, password = MemberPassword },
            Ct);
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);

        return await LoginAsync(email, MemberPassword);
    }

    private async Task<AuthResponse> LoginAsync(string email, string password)
    {
        using var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginCommand(email, password), Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>(Ct);
        Assert.NotNull(auth);
        return auth;
    }
}
