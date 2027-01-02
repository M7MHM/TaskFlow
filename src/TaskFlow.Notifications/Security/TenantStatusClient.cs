using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace TaskFlow.Notifications.Security;

public sealed class TaskFlowApiOptions
{
    public const string SectionName = "TaskFlowApi";

    [Required]
    [Url]
    public string BaseUrl { get; set; } = string.Empty;
}

/// <summary>
/// Asks the API, with the caller's own token, whether the caller's tenant may continue. Not cached here: the API already
/// caches the status (Caching:TenantStatusExpiration), and a second cache would double that delay.
/// </summary>
public sealed class TenantStatusClient(HttpClient httpClient)
{
    private const string StatusPath = "/api/tenants/current/status";

    public async Task<HttpResponseMessage> GetStatusAsync(string authorization, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, StatusPath);
        request.Headers.TryAddWithoutValidation(HeaderNames.Authorization, authorization);

        return await httpClient.SendAsync(request, cancellationToken);
    }
}

public static class TenantStatusRegistration
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static IServiceCollection AddTenantStatus(this IServiceCollection services)
    {
        services.AddOptions<TaskFlowApiOptions>()
            .BindConfiguration(TaskFlowApiOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient<TenantStatusClient>((provider, client) =>
            {
                client.BaseAddress = new Uri(provider.GetRequiredService<IOptions<TaskFlowApiOptions>>().Value.BaseUrl);
                client.Timeout = Timeout;
            })
            // A followed redirect drops the Authorization header, and the resulting 401 would look like a rejected tenant.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

        return services;
    }
}
