using Identity.Application.Persistence;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Hosting;

public static class PersistenceServiceCollectionExtensions
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddIdentityPersistence(this IServiceCollection services, bool development)
    {
        services.AddOptions<DatabaseOptions>()
            .BindConfiguration(DatabaseOptions.SectionName)
            .Configure<IConfiguration>((database, configuration) =>
            {
                database.Provider ??= development ? DatabaseOptions.Sqlite : DatabaseOptions.PostgreSql;
                database.ConnectionString = configuration.GetConnectionString(database.Provider);
            })
            .Validate(database => database.Provider == DatabaseOptions.PostgreSql ||
                (development && database.Provider == DatabaseOptions.Sqlite),
                "Database:Provider must be PostgreSql, or Sqlite in Development.")
            .Validate(database => !string.IsNullOrWhiteSpace(database.ConnectionString),
                "ConnectionStrings must include a connection string for the selected Database:Provider.")
            .ValidateOnStart();

        services.AddDbContext<PostgresIdentityDatabase>((sp, options) =>
            options.UseNpgsql(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString!));
        if (development)
        {
            services.AddDbContext<SqliteIdentityDatabase>((sp, options) =>
                options.UseSqlite(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString!));
        }

        services.AddScoped<IdentityDatabase>(sp =>
            sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.Provider == DatabaseOptions.Sqlite
                ? sp.GetRequiredService<SqliteIdentityDatabase>()
                : sp.GetRequiredService<PostgresIdentityDatabase>());
        services.AddSingleton<IDatabaseAvailability, DatabaseAvailability>();
        services.AddHealthChecks().AddCheck<DatabaseReadiness>("identity-database", tags: [ReadyTag]);
        return services;
    }
}
