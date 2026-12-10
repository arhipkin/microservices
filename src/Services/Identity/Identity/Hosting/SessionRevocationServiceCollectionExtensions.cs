using Identity.Application.Authentication;
using Identity.Infrastructure.Authentication;
using Identity.Infrastructure.Configuration;
using StackExchange.Redis;

namespace Identity.Hosting;

internal static class SessionRevocationServiceCollectionExtensions
{
    public static IServiceCollection AddSessionRevocation(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SessionRevocationOptions>()
            .BindConfiguration(SessionRevocationOptions.SectionName)
            .Validate(options => options.MarkerLifetime > TimeSpan.Zero,
                "SessionRevocation:MarkerLifetime must be positive.")
            .Validate(options => !options.UsesRedis || CanParseConnection(options.RedisConnectionString!),
                "SessionRevocation:RedisConnectionString must be a valid Redis connection string.")
            .ValidateOnStart();

        // Local acceptance keeps the database authoritative without Redis; tests can also
        // supply a controllable implementation before the composition root runs.
        if (services.Any(descriptor => descriptor.ServiceType == typeof(ISessionRevocationStore)))
        {
            return services;
        }

        SessionRevocationOptions options = configuration.GetSection(SessionRevocationOptions.SectionName)
            .Get<SessionRevocationOptions>() ?? new SessionRevocationOptions();
        if (!options.UsesRedis)
        {
            services.AddSingleton<ISessionRevocationStore, NoOpSessionRevocationStore>();
            return services;
        }

        services.AddSingleton<IConnectionMultiplexer>(_ =>
            ConnectionMultiplexer.Connect(BuildConnection(options.RedisConnectionString!)));
        services.AddSingleton<ISessionRevocationStore, RedisSessionRevocationStore>();
        return services;
    }

    private static bool CanParseConnection(string connectionString)
    {
        try
        {
            _ = ConfigurationOptions.Parse(connectionString);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static ConfigurationOptions BuildConnection(string connectionString)
    {
        ConfigurationOptions connection = ConfigurationOptions.Parse(connectionString);
        connection.AbortOnConnectFail = false;
        connection.ConnectTimeout = 2000;
        connection.AsyncTimeout = 1000;
        connection.SyncTimeout = 1000;
        return connection;
    }
}
