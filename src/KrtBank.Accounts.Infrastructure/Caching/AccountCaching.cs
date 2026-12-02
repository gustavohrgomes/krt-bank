using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

namespace KrtBank.Accounts.Infrastructure.Caching;

/// <summary>FusionCache with L1 in memory, L2 Redis and a Redis backplane (ADR 0002).</summary>
public static class AccountCaching
{
    public static readonly TimeSpan Duration = TimeSpan.FromHours(24);
    public static readonly TimeSpan JitterMaxDuration = TimeSpan.FromHours(2);

    /// <summary>
    /// Fail-safe keeps an entry for ~2h <em>after</em> its logical expiry. FusionCache counts
    /// <c>FailSafeMaxDuration</c> from the write, so it is Duration + 2h; a value below Duration
    /// would be normalized away (no fail-safe window) with an "incoherent options" warning.
    /// </summary>
    public static readonly TimeSpan FailSafeMaxDuration = Duration + TimeSpan.FromHours(2);

    public static IServiceCollection AddAccountCache(this IServiceCollection services, string redisConnectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(redisConnectionString);

        services
            .AddFusionCache()
            .WithOptions(options =>
            {
                // Redis down is fail-open: the error is logged as a warning and the read falls through
                // to L1 or the database (ReThrowDistributedCacheExceptions stays false).
                options.DistributedCacheErrorsLogLevel = LogLevel.Warning;
                options.BackplaneErrorsLogLevel = LogLevel.Warning;
                options.FailSafeActivationLogLevel = LogLevel.Warning;
            })
            .WithDefaultEntryOptions(entry =>
            {
                entry.Duration = Duration;
                entry.JitterMaxDuration = JitterMaxDuration;
                entry.IsFailSafeEnabled = true;
                entry.FailSafeMaxDuration = FailSafeMaxDuration;
            })
            .WithSerializer(new FusionCacheSystemTextJsonSerializer())
            .WithDistributedCache(new RedisCache(new RedisCacheOptions
            {
                ConfigurationOptions = RedisOptions(redisConnectionString),
            }))
            .WithStackExchangeRedisBackplane(backplane =>
                backplane.ConfigurationOptions = RedisOptions(redisConnectionString));

        services.AddSingleton<AccountCache>();
        return services;
    }

    /// <summary>
    /// Never abort on connect: the API must start, and read from the database, with Redis down.
    /// Fail fast while disconnected: the default backlog holds each command until the 5s async timeout,
    /// which would turn every read into a 5s read while Redis is down.
    /// </summary>
    private static ConfigurationOptions RedisOptions(string connectionString)
    {
        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        return options;
    }
}
