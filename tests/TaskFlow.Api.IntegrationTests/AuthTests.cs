using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Application.Abstractions;
using TaskFlow.Application.Common;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Application.Features.Projects;
using static TaskFlow.Api.IntegrationTests.Infrastructure.ApiTestExtensions;

namespace TaskFlow.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class AuthTests(ApiFactory factory)
{
    private const string RegisterUrl = "/api/auth/register-tenant";
    private const string LoginUrl = "/api/auth/login";

    [Fact]
    public async Task Register_WithDuplicateSlug_Returns409()
    {
        using var client = factory.CreateClient();
        var original = ApiFactory.NewRegistration("dup-slug");

        var first = await client.PostAsJsonAsync(RegisterUrl, original, Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // Same slug, everything else different.
        var duplicate = ApiFactory.NewRegistration("dup-slug") with { Slug = original.Slug };
        var second = await client.PostAsJsonAsync(RegisterUrl, duplicate, Ct);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await ApiFactory.ReadProblemAsync(second);
        Assert.Equal("Tenant.SlugAlreadyTaken", problem.GetString("code"));
    }

    [Fact]
    public async Task Register_WithDuplicateEmail_Returns409()
    {
        using var client = factory.CreateClient();
        var original = ApiFactory.NewRegistration("dup-email");

        var first = await client.PostAsJsonAsync(RegisterUrl, original, Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // Same email, everything else (including the slug) different.
        var duplicate = ApiFactory.NewRegistration("dup-email") with { AdminEmail = original.AdminEmail };
        var second = await client.PostAsJsonAsync(RegisterUrl, duplicate, Ct);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await ApiFactory.ReadProblemAsync(second);
        Assert.Equal("User.EmailAlreadyInUse", problem.GetString("code"));
    }

    [Fact]
    public async Task Login_WithWrongPassword_And_WithUnknownEmail_Return401WithTheSameCode()
    {
        var tenant = await factory.RegisterTenantAsync("login");
        using var client = factory.CreateClient();

        var wrongPassword = await client.PostAsJsonAsync(
            LoginUrl,
            new LoginCommand(tenant.Email, "Wrong-Passw0rd!"),
            Ct);

        var unknownEmail = await client.PostAsJsonAsync(
            LoginUrl,
            new LoginCommand($"nobody-{Guid.NewGuid():N}@unknown.test", ApiFactory.DefaultPassword),
            Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);

        var wrongPasswordCode = (await ApiFactory.ReadProblemAsync(wrongPassword)).GetString("code");
        var unknownEmailCode = (await ApiFactory.ReadProblemAsync(unknownEmail)).GetString("code");

        Assert.False(string.IsNullOrEmpty(wrongPasswordCode));
        Assert.Equal(wrongPasswordCode, unknownEmailCode);
    }

    [Fact]
    public async Task Login_WithUnknownEmail_VerifiesADecoyOnce_AndAnswersLikeAWrongPassword()
    {
        var tenant = await factory.RegisterTenantAsync("login-decoy");
        var hasher = new RecordingPasswordHasher(factory.Services.GetRequiredService<IPasswordHasher>());

        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IPasswordHasher>(hasher)));
        using var client = host.CreateClient();

        var unknownEmail = await client.PostAsJsonAsync(
            LoginUrl,
            new LoginCommand($"nobody-{Guid.NewGuid():N}@unknown.test", "Wrong-Passw0rd!"),
            Ct);

        // The same work as for a real user: one verification, only against the decoy.
        Assert.Equal(hasher.DecoyHash, Assert.Single(hasher.VerifiedHashes));

        var wrongPassword = await client.PostAsJsonAsync(
            LoginUrl,
            new LoginCommand(tenant.Email, "Wrong-Passw0rd!"),
            Ct);

        Assert.Equal(2, hasher.VerifiedHashes.Count);

        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(wrongPassword.StatusCode, unknownEmail.StatusCode);
        Assert.Equal(
            (await ApiFactory.ReadProblemAsync(wrongPassword)).GetString("code"),
            (await ApiFactory.ReadProblemAsync(unknownEmail)).GetString("code"));
    }

    [Fact]
    public async Task Login_WithCorrectCredentials_Returns200_WithAWorkingToken()
    {
        var tenant = await factory.RegisterTenantAsync("login");
        using var anonymous = factory.CreateClient();

        var login = await anonymous.PostAsJsonAsync(
            LoginUrl,
            new LoginCommand(tenant.Email, ApiFactory.DefaultPassword),
            Ct);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>(Ct);
        Assert.NotNull(auth);
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.Equal(tenant.UserId, auth.UserId);
        Assert.Equal(tenant.TenantId, auth.TenantId);

        using var authenticated = factory.CreateClient(auth.AccessToken);
        var projects = await authenticated.GetAsync("/api/projects", Ct);

        Assert.Equal(HttpStatusCode.OK, projects.StatusCode);
        var list = (await projects.Content.ReadFromJsonAsync<PagedResponse<ProjectSummaryResponse>>(Ct))?.Items;
        Assert.NotNull(list);
    }

    [Fact]
    public async Task IssuedToken_HasATimeOrderedVersion7Jti()
    {
        var tenant = await factory.RegisterTenantAsync("jti");

        var jti = new JsonWebToken(tenant.AccessToken).Id;

        Assert.True(Guid.TryParse(jti, out var id), "jti should be a Guid.");
        Assert.Equal(7, id.Version);
    }

    [Fact]
    public async Task GetProjects_WithoutToken_Returns401_WithProblemDetailsBody()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/projects", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await ApiFactory.ReadProblemAsync(response);
    }

    /// <summary>The real hasher, recording which hash every <see cref="Verify"/> call was made against.</summary>
    private sealed class RecordingPasswordHasher(IPasswordHasher inner) : IPasswordHasher
    {
        public ConcurrentQueue<string> VerifiedHashes { get; } = new();

        public string DecoyHash => inner.DecoyHash;

        public string Hash(string password) => inner.Hash(password);

        public bool Verify(string password, string passwordHash)
        {
            VerifiedHashes.Enqueue(passwordHash);
            return inner.Verify(password, passwordHash);
        }
    }
}
