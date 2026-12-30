using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Infrastructure.Caching;

public sealed class CachingOptions
{
    public const string SectionName = "Caching";

    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan Expiration { get; set; } = TimeSpan.FromMinutes(5);

    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan LocalExpiration { get; set; } = TimeSpan.FromMinutes(1);

    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan TenantStatusExpiration { get; set; } = TimeSpan.FromSeconds(30);
}
