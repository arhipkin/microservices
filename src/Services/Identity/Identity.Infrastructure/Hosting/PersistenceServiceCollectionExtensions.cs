using Identity.Application.Persistence;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Hosting;

public static class PersistenceServiceCollectionExtensions
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddIdentityPersistence(this IServiceCollection services)
    {
        services.AddOptions<DatabaseOptions>()
            .Configure<IConfiguration>((database, configuration) =>
                database.ConnectionString = configuration.GetConnectionString(DatabaseOptions.PostgreSql))
            .Validate(database => !string.IsNullOrWhiteSpace(database.ConnectionString),
                "ConnectionStrings:PostgreSql must be configured.")
            .ValidateOnStart();

        services.AddDbContext<PostgresIdentityDatabase>((sp, options) =>
            options.UseNpgsql(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString!));
        services.AddScoped<IdentityDatabase>(sp => sp.GetRequiredService<PostgresIdentityDatabase>());
        services.AddSingleton<IDatabaseAvailability, DatabaseAvailability>();
        services.AddHealthChecks().AddCheck<DatabaseReadiness>("identity-database", tags: [ReadyTag]);
        return services;
    }
}
