using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class PostgresMigrationTests
{
    [Fact]
    public async Task ReleaseCommand_MissingConnection_FailsBeforeStartingHost()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var result = await RunMigrationAsync(null, deadline.Token);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("ConnectionStrings__PostgreSql", result.Error);
    }

    [PostgresFact]
    public async Task ReleaseCommand_AppliesMigrationsToCleanDatabase_AndIdentityCanRegister()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, initializeDatabase: async (services, token) =>
        {
            var database = services.GetRequiredService<IdentityDatabase>();
            var connection = new NpgsqlConnectionStringBuilder(database.Database.GetConnectionString());
            var readOnly = new NpgsqlConnectionStringBuilder(connection.ConnectionString)
            {
                Options = "-c default_transaction_read_only=on",
            };

            var failed = await RunMigrationAsync(readOnly.ConnectionString, token);
            Assert.Equal(1, failed.ExitCode);
            Assert.Contains("PostgreSQL migration failed", failed.Error);
            Assert.Empty(await database.Database.GetAppliedMigrationsAsync(token));

            var applied = await RunMigrationAsync(connection.ConnectionString, token);
            Assert.True(applied.ExitCode == 0, applied.Error);
        });

        using HttpResponseMessage ready = await fixture.Client.GetAsync("/health/ready", ct);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        using HttpResponseMessage registration = await fixture.Client.PostAsJsonAsync("/identity/register",
            new { email = "migration@example.org", password = "Original1!" }, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
    }

    [PostgresFact]
    public async Task ReplicaStartingOnEmptyDatabase_DoesNotCreateSchemaObjects()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, initializeDatabase: (_, _) => Task.CompletedTask);

        using HttpResponseMessage live = await fixture.Client.GetAsync("/health/live", ct);
        using HttpResponseMessage ready = await fixture.Client.GetAsync("/health/ready", ct);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);

        await using AsyncServiceScope scope = fixture.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        var tables = await database.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_tables WHERE schemaname = current_schema()
            """).SingleAsync(ct);
        Assert.Equal(0, tables);
    }

    private static async Task<(int ExitCode, string Error)> RunMigrationAsync(string? connectionString, CancellationToken ct)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            ArgumentList = { typeof(Program).Assembly.Location, "migrate-postgresql" },
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment.Remove("ConnectionStrings__PostgreSql");
        if (connectionString is not null)
        {
            start.Environment["ConnectionStrings__PostgreSql"] = connectionString;
        }

        using var process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync(ct);
        try
        {
            await process.WaitForExitAsync(ct);
            return (process.ExitCode, await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("IDENTITY_TEST_POSTGRES")))
            {
                Skip = "Set IDENTITY_TEST_POSTGRES to run against PostgreSQL.";
            }
        }
    }
}
