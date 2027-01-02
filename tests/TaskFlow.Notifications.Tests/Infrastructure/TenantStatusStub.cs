using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Notifications.Security;

namespace TaskFlow.Notifications.Tests.Infrastructure;

/// <summary>Stands in for the API behind <see cref="TenantStatusClient"/> (the real one is covered by the end-to-end tests).</summary>
internal static class TenantStatusStub
{
    public static void StubTenantStatus(
        this IServiceCollection services,
        Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        services.AddHttpClient<TenantStatusClient>()
            .ConfigurePrimaryHttpMessageHandler(() => new Handler(respond));

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
}
