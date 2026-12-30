using Microsoft.AspNetCore.Mvc.Testing;

namespace TaskFlow.Api.IntegrationTests.Infrastructure;

internal static class UnreachableRedis
{
    /// <summary>
    /// A host like the shared one (same database and signing key), but configured with a Redis nobody listens on: the
    /// L2 cache is registered and every call to it fails.
    /// </summary>
    public static WebApplicationFactory<Program> WithUnreachableRedis(this ApiFactory factory) =>
        factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1"));
}
