using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using TaskFlow.Application.Abstractions;
using TaskFlow.Infrastructure.Caching;
using TaskFlow.Infrastructure.HealthChecks;
using TaskFlow.Infrastructure.Messaging;
using TaskFlow.Infrastructure.Persistence;
using TaskFlow.Infrastructure.Persistence.Errors;
using TaskFlow.Infrastructure.Persistence.Interceptors;
using TaskFlow.Infrastructure.Security;
using TaskFlow.Infrastructure.Tenancy;

namespace TaskFlow.Infrastructure;

public static class DependencyInjection
{
    private const int RedisTimeoutMilliseconds = 1000;

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSecurity();
        services.AddScoped<TenantProvider>();
        services.AddScoped<ITenantProvider>(sp => sp.GetRequiredService<TenantProvider>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<TenantProvider>());
        services.AddScoped<ITenantStatus, TenantStatus>();
        services.AddSingleton<ITenantRunner, TenantRunner>();
        services.AddPersistence(configuration);
        services.AddCaching(configuration);
        services.AddMessaging(configuration);
        services.AddInfrastructureHealthChecks(configuration);
        return services;
    }

    private static IServiceCollection AddCaching(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CachingOptions>()
            .BindConfiguration(CachingOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // One API instance only: HybridCache reads a tag's invalidation time from Redis once per process, so a second
        // instance could serve stale data for up to Expiration (https://github.com/dotnet/extensions/issues/7411).
        services.AddHybridCache();
        services.AddOptions<HybridCacheOptions>()
            .Configure<IOptions<CachingOptions>>((hybrid, caching) => hybrid.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = caching.Value.Expiration,
                LocalCacheExpiration = caching.Value.LocalExpiration,
            });

        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                // The cache is optional: fail fast when Redis is down instead of holding requests for the
                // 5-second default.
                var redis = ConfigurationOptions.Parse(redisConnectionString);
                redis.AbortOnConnectFail = false;
                redis.ConnectTimeout = RedisTimeoutMilliseconds;
                redis.SyncTimeout = RedisTimeoutMilliseconds;
                redis.AsyncTimeout = RedisTimeoutMilliseconds;
                redis.BacklogPolicy = BacklogPolicy.FailFast;

                options.ConfigurationOptions = redis;
                options.InstanceName = "taskflow:";
            });
        }

        services.AddScoped<ITenantCache, TenantCache>();

        return services;
    }

    private static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'Database' is not configured.");

        services.AddScoped<DomainEventsDispatcherInterceptor>();

        services.AddDbContext<CatalogDbContext>((sp, options) => options
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable(CatalogDbContext.MigrationsHistoryTable))
            .AddInterceptors(sp.GetRequiredService<DomainEventsDispatcherInterceptor>()));

        services.AddScoped<ICatalogDbContext>(sp => sp.GetRequiredService<CatalogDbContext>());

        services.AddSingleton<IUniqueConstraintMapper, NpgsqlUniqueConstraintMapper>();

        services.AddScoped<TenantSaveChangesInterceptor>();

        services.AddDbContext<TenantDbContext>((sp, options) =>
            options.UseNpgsql(connectionString, npgsql =>
                    npgsql.MigrationsHistoryTable(TenantDbContext.MigrationsHistoryTable))
                // Order matters: domain events run first, so the tenant rules also stamp and check what their
                // handlers add, and a blocked cross-tenant write rolls back the staged outbox rows too.
                .AddInterceptors(
                    sp.GetRequiredService<DomainEventsDispatcherInterceptor>(),
                    sp.GetRequiredService<TenantSaveChangesInterceptor>()));

        services.AddScoped<ITenantDbContext>(sp => sp.GetRequiredService<TenantDbContext>());
        return services;
    }

    private static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(
                options => !JwtOptions.IsPubliclyKnownSecret(options.Secret),
                JwtOptions.MissingOrPubliclyKnownSecretMessage)
            .ValidateOnStart();

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();

        return services;
    }
}
