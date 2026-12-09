using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSecurity();
        services.AddScoped<TenantProvider>();
        services.AddScoped<ITenantProvider>(sp => sp.GetRequiredService<TenantProvider>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<TenantProvider>());
        services.AddPersistence(configuration);
        services.AddCaching(configuration);
        services.AddMessaging(configuration);
        services.AddInfrastructureHealthChecks(configuration);
        return services;
    }

    private static IServiceCollection AddCaching(this IServiceCollection services, IConfiguration configuration)
    {
        // HybridCache is two-level:
        //  - L1: in-process memory of each API instance. Fastest, but private to that instance, so it is kept
        //    short (LocalCacheExpiration) to bound how long another instance may serve a stale copy.
        //  - L2: an IDistributedCache shared by all instances (Redis here). HybridCache uses it automatically
        //    when one is registered. Without Redis the cache is L1-only, which is fine for a single instance,
        //    development and tests.
        // HybridCache also prevents cache stampedes: concurrent misses for the same key run the factory once.
        services.AddOptions<CachingOptions>()
            .BindConfiguration(CachingOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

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
                options.Configuration = redisConnectionString;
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

        // Stateless: maps a unique-index violation (the losing side of a race) to the error of the field that collided.
        services.AddSingleton<IUniqueConstraintMapper, NpgsqlUniqueConstraintMapper>();

        services.AddScoped<TenantSaveChangesInterceptor>();

        services.AddDbContext<TenantDbContext>((sp, options) =>
            options.UseNpgsql(connectionString, npgsql =>
                    npgsql.MigrationsHistoryTable(TenantDbContext.MigrationsHistoryTable))
                // Order matters, interceptors run in registration order. Domain event handlers run first, so anything
                // they add to this save (outbox rows today, possibly tenant entities later) is still seen by the tenant
                // rules that run next: new tenant rows get stamped and cross-tenant writes fail the WHOLE save,
                // including the outbox rows staged by the handlers.
                .AddInterceptors(
                    sp.GetRequiredService<DomainEventsDispatcherInterceptor>(),
                    sp.GetRequiredService<TenantSaveChangesInterceptor>()));

        services.AddScoped<ITenantDbContext>(sp => sp.GetRequiredService<TenantDbContext>());
        return services;
    }

    private static IServiceCollection AddSecurity(this IServiceCollection services)
    {
        // ValidateOnStart: a missing, too short or publicly known signing secret stops the app at startup instead of
        // letting it issue (and accept) tokens anyone could forge.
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
