using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    [Theory]
    [InlineData("register", "CompanyName")]
    [InlineData("register", "Slug")]
    [InlineData("register", "AdminFullName")]
    [InlineData("register", "AdminEmail")]
    [InlineData("register", "AdminPassword")]
    [InlineData("login", "Email")]
    [InlineData("login", "Password")]
    [InlineData("member", "FullName")]
    [InlineData("member", "Email")]
    [InlineData("member", "Password")]
    [InlineData("project", "Name")]
    [InlineData("project", "Description")]
    [InlineData("rename", "Name")]
    [InlineData("task", "Title")]
    public async Task TextWithANullCharacter_Returns400_ForThatField(string request, string field)
    {
        var tenant = await factory.RegisterTenantAsync("control-chars");
        using var client = factory.CreateClient(tenant.AccessToken);
        var projectId = request is "rename" or "task" ? await client.CreateProjectAsync("Control characters") : Guid.Empty;

        var (path, body) = request switch
        {
            "register" => ("/api/auth/register-tenant", JsonSerializer.SerializeToNode(ApiFactory.NewRegistration())!),
            "login" => ("/api/auth/login", new JsonObject { ["Email"] = tenant.Email, ["Password"] = ApiFactory.DefaultPassword }),
            "member" => ("/api/users", new JsonObject { ["FullName"] = "New Member", ["Email"] = "new@member.test", ["Password"] = ApiFactory.DefaultPassword }),
            "project" => ("/api/projects", new JsonObject { ["Name"] = "Project", ["Description"] = "Description" }),
            "rename" => ($"/api/projects/{projectId}/name", new JsonObject { ["Name"] = "Renamed" }),
            "task" => ($"/api/projects/{projectId}/tasks", new JsonObject { ["Title"] = "Task", ["Priority"] = "Low" }),
            _ => throw new ArgumentOutOfRangeException(nameof(request)),
        };
        body[field] = body[field]!.GetValue<string>().Insert(2, "\0");

        var response = request == "rename"
            ? await client.PutAsJsonAsync(path, body, Ct)
            : await client.PostAsJsonAsync(path, body, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ApiFactory.ReadProblemAsync(response);
        Assert.Contains(
            problem.GetProperty("errors").GetProperty(field).EnumerateArray(),
            message => message.GetString()!.EndsWith("must not contain control characters.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("bell \u0007", HttpStatusCode.BadRequest)]
    [InlineData("escape \u001b", HttpStatusCode.BadRequest)]
    [InlineData("delete \u007f", HttpStatusCode.BadRequest)]
    [InlineData("next line \u0085", HttpStatusCode.BadRequest)]
    [InlineData("tab\tand\r\nnew lines", HttpStatusCode.Created)]
    [InlineData("عربي, é and 🚀", HttpStatusCode.Created)]
    public async Task ControlCharacters_AreRejected_ExceptNormalWhitespace(string description, HttpStatusCode expected)
    {
        var tenant = await factory.RegisterTenantAsync("control-chars");
        using var client = factory.CreateClient(tenant.AccessToken);

        var response = await client.PostAsJsonAsync("/api/projects", new { name = "Control characters", description }, Ct);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(11 * 365)] // more than ten years ahead
    [InlineData(-2 * 365)] // more than one year ago
    public async Task AddTask_WithDueDateOutOfRange_Returns400_ForDueDate(int daysFromNow)
    {
        var tenant = await factory.RegisterTenantAsync("validation");
        using var client = factory.CreateClient(tenant.AccessToken);
        var projectId = await client.CreateProjectAsync("Due dates");

        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/tasks",
            new { title = "Far away", priority = "Low", dueDate = DateTimeOffset.UtcNow.AddDays(daysFromNow) },
            Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ApiFactory.ReadProblemAsync(response);
        Assert.True(problem.GetProperty("errors").TryGetProperty("DueDate", out _), "Expected an error for DueDate.");
    }

    [Theory]
    [InlineData(-300)] // a recently missed deadline
    [InlineData(9 * 365)] // far, but within ten years
    public async Task AddTask_WithDueDateInRange_Returns201(int daysFromNow)
    {
        var tenant = await factory.RegisterTenantAsync("validation");
        using var client = factory.CreateClient(tenant.AccessToken);
        var projectId = await client.CreateProjectAsync("Due dates");

        await client.AddTaskAsync(projectId, "In range", dueDate: DateTimeOffset.UtcNow.AddDays(daysFromNow).ToString("O"));
    }
}
