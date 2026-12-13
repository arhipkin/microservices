using Identity.Infrastructure.Hosting;

namespace Identity.Hosting;

internal static class PostgresMigrationCli
{
    public const string Name = "migrate-postgresql";

    public static async Task<int> RunAsync(string[] args)
    {
        const string connectionVariable = "ConnectionStrings__PostgreSql";
        if (args.Length != 1)
        {
            Console.Error.WriteLine($"Usage: dotnet Identity.Api.dll {Name}");
            return 1;
        }

        string? connectionString = Environment.GetEnvironmentVariable(connectionVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.Error.WriteLine($"Set {connectionVariable} for the PostgreSQL migration step.");
            return 1;
        }

        try
        {
            await PostgresSchemaMigration.ApplyAsync(connectionString);
            Console.WriteLine("PostgreSQL schema is up to date.");
            return 0;
        }
        catch (Exception exception)
        {
            // Provider exception messages can contain connection or SQL details.
            Console.Error.WriteLine($"PostgreSQL migration failed ({exception.GetType().Name}). Stop the release.");
            return 1;
        }
    }
}
