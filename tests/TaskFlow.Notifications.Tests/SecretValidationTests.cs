using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TaskFlow.Notifications.Messaging;
using TaskFlow.Notifications.Security;

namespace TaskFlow.Notifications.Tests;

/// <summary>
/// The Notifications service must refuse to start with a JWT signing secret that is missing, too short or publicly
/// known. Not in the shared Notifications collection: each test builds its own host, which must fail while starting.
/// </summary>
public sealed class SecretValidationTests
{
    // The value that used to be committed to appsettings.json. It stays in git history, so it must never work again.
    private const string CommittedSecret = "CHANGE_ME_DEV_ONLY_32_CHARS_MINIMUM_KEY";

    [Fact]
    public Task Startup_Fails_WithTheSecretThatWasCommittedToTheRepository() =>
        AssertStartupFailsAsync(CommittedSecret, JwtSettings.MissingOrPubliclyKnownSecretMessage);

    [Fact]
    public Task Startup_Fails_WithAnEmptySecret() =>
        AssertStartupFailsAsync(string.Empty, JwtSettings.MissingOrPubliclyKnownSecretMessage);

    [Fact]
    public Task Startup_Fails_WithA31CharacterSecret() =>
        AssertStartupFailsAsync(
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))[..31],
            JwtSettings.SecretTooShortMessage);

    private static async Task AssertStartupFailsAsync(string secret, string expectedError)
    {
        await using var factory = new WebApplicationFactory<Program>();
        var application = factory.WithWebHostBuilder(builder =>
        {
            // Not Development: there the service migrates its database before the host starts, and this test must not
            // touch any database. The unreachable connection string makes that failure loud if the override is lost.
            builder.UseEnvironment(Environments.Production);

            builder.UseSetting("Jwt:Secret", secret);
            builder.UseSetting("ConnectionStrings:Notifications", "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused");
            builder.UseSetting(MessagingRegistration.TransportKey, nameof(MessagingTransport.InMemory));
        });

        var exception = Assert.Throws<OptionsValidationException>(() => application.Services);

        Assert.Contains("Jwt:Secret", exception.Message, StringComparison.Ordinal);
        Assert.Contains(expectedError, exception.Message, StringComparison.Ordinal);
    }
}
