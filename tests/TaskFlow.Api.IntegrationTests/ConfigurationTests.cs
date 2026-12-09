using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TaskFlow.Api.IntegrationTests.Infrastructure;
using TaskFlow.Infrastructure.Caching;

namespace TaskFlow.Api.IntegrationTests;

/// <summary>Cache lifetimes come from configuration, with the previous hard-coded values as defaults.</summary>
[Collection(ApiCollection.Name)]
public sealed class ConfigurationTests(ApiFactory factory)
{
    [Fact]
    public void CacheLifetimes_DefaultToTheHistoricValues()
    {
        var caching = factory.Services.GetRequiredService<IOptions<CachingOptions>>().Value;
        var hybrid = factory.Services.GetRequiredService<IOptions<HybridCacheOptions>>().Value;

        Assert.Equal(TimeSpan.FromMinutes(5), caching.Expiration);
        Assert.Equal(TimeSpan.FromMinutes(1), caching.LocalExpiration);
        Assert.Equal(TimeSpan.FromSeconds(30), caching.TenantStatusExpiration);
        Assert.Equal(TimeSpan.FromMinutes(5), hybrid.DefaultEntryOptions?.Expiration);
        Assert.Equal(TimeSpan.FromMinutes(1), hybrid.DefaultEntryOptions?.LocalCacheExpiration);
    }

    [Fact]
    public async Task CacheLifetimes_AreReadFromConfiguration()
    {
        await using var configured = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Caching:Expiration", "00:02:00");
            builder.UseSetting("Caching:LocalExpiration", "00:00:20");
            builder.UseSetting("Caching:TenantStatusExpiration", "00:00:05");
        });

        var caching = configured.Services.GetRequiredService<IOptions<CachingOptions>>().Value;
        var hybrid = configured.Services.GetRequiredService<IOptions<HybridCacheOptions>>().Value;

        Assert.Equal(TimeSpan.FromSeconds(5), caching.TenantStatusExpiration);
        Assert.Equal(TimeSpan.FromMinutes(2), hybrid.DefaultEntryOptions?.Expiration);
        Assert.Equal(TimeSpan.FromSeconds(20), hybrid.DefaultEntryOptions?.LocalCacheExpiration);
    }
}
