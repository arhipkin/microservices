using Identity.Application.Authentication;
using Identity.Application.Registration;
using Identity.Infrastructure.Mail;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OpenIddict.Server;

namespace Identity.IntegrationTests;

internal sealed class IdentityFixture : IAsyncDisposable
{
    public const string TestClientId = "integration-client";
    public const string TestRedirectUri = "https://client.example/callback";

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("identity-tests-");
    private string? _schema;
    private WebApplication? _app;

    public HttpClient Client { get; private set; } = null!; // Assigned before CreateAsync returns.
    public string MailboxDirectory => Path.Combine(_directory.FullName, "mailbox");
    public IServiceProvider Services => (_app ?? throw new InvalidOperationException("Host has not been built.")).Services;

    public static async Task<IdentityFixture> CreateAsync(CancellationToken ct, bool enabled = true,
        IInterceptor? interceptor = null, IConfirmationMailbox? mailbox = null, bool unavailable = false,
        TimeSpan? confirmationLifetime = null, TimeSpan? resendPause = null,
        Func<IServiceProvider, CancellationToken, Task>? initializeDatabase = null,
        TimeSpan? authorizationCodeLifetime = null, TimeSpan? sessionLifetime = null,
        TimeSpan? accessTokenLifetime = null, int? failedLoginLimit = null, TimeSpan? lockoutDuration = null,
        ISessionRevocationStore? revocationStore = null, string? redisConnectionString = null,
        IReadOnlyDictionary<string, string?>? extraConfiguration = null,
        Action<OpenIddictServerOptions>? configureOidc = null, IPasswordHasher<IdentityUser>? passwordHasher = null,
        Action<WebApplicationBuilder>? configureLoopback = null, bool sqliteOnly = false, bool production = false,
        string? sharedPostgres = null)
    {
        var fixture = new IdentityFixture();
        try
        {
            await fixture.StartAsync(enabled, interceptor, mailbox, unavailable, confirmationLifetime, resendPause,
                initializeDatabase, authorizationCodeLifetime, sessionLifetime, accessTokenLifetime, failedLoginLimit,
                lockoutDuration, revocationStore, redisConnectionString, extraConfiguration, configureOidc, passwordHasher,
                configureLoopback, sqliteOnly, production, sharedPostgres, ct);
            return fixture;
        }
        catch
        {
            await fixture.DisposeAsync();
            throw;
        }
    }

    public AsyncServiceScope CreateScope()
    {
        return Services.CreateAsyncScope();
    }

    public HttpClient CreateClient()
    {
        return (_app ?? throw new InvalidOperationException("Host is not running.")).GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        if (_app is not null)
        {
            if (_app.Lifetime.ApplicationStarted.IsCancellationRequested)
            {
                await _app.StopAsync();
            }

            await _app.DisposeAsync();
        }

        if (_schema is not null)
        {
            await ExecutePostgresAsync($"DROP SCHEMA {_schema} CASCADE", CancellationToken.None);
        }

        _directory.Delete(recursive: true);
    }

    private async Task StartAsync(bool enabled, IInterceptor? interceptor, IConfirmationMailbox? mailbox, bool unavailable,
        TimeSpan? confirmationLifetime, TimeSpan? resendPause,
        Func<IServiceProvider, CancellationToken, Task>? initializeDatabase,
        TimeSpan? authorizationCodeLifetime, TimeSpan? sessionLifetime, TimeSpan? accessTokenLifetime,
        int? failedLoginLimit, TimeSpan? lockoutDuration, ISessionRevocationStore? revocationStore,
        string? redisConnectionString, IReadOnlyDictionary<string, string?>? extraConfiguration,
        Action<OpenIddictServerOptions>? configureOidc, IPasswordHasher<IdentityUser>? passwordHasher,
        Action<WebApplicationBuilder>? configureLoopback, bool sqliteOnly, bool production,
        string? sharedPostgres, CancellationToken ct)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = production ? "Production" : "Development",
        });
        if (configureLoopback is null)
        {
            builder.WebHost.UseTestServer();
        }
        else
        {
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            configureLoopback(builder);
        }
        if (!production)
        {
            builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        }
        else
        {
            // Keep the production key ring and HTTP pipeline; replace only external mail delivery.
            builder.Services.AddSingleton<IConfirmationPublisher, AcceptingConfirmationPublisher>();
        }
        bool postgres = sharedPostgres is not null ||
            (!sqliteOnly && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("IDENTITY_TEST_POSTGRES")));
        var configuration = new Dictionary<string, string?>
        {
            ["Registration:Enabled"] = enabled.ToString(),
            ["Confirmation:GatewayOrigin"] = "https://gateway.example",
            ["Database:Provider"] = postgres ? "PostgreSql" : "Sqlite",
            ["DevelopmentMailbox:Directory"] = MailboxDirectory,
            ["Oidc:Issuer"] = "https://gateway.example",
            ["Oidc:Clients:0:ClientId"] = TestClientId,
            ["Oidc:Clients:0:RedirectUris:0"] = TestRedirectUri,
        };

        if (confirmationLifetime is { } lifetime)
        {
            configuration["Confirmation:Lifetime"] = lifetime.ToString();
        }

        if (resendPause is { } pause)
        {
            configuration["Confirmation:ResendPause"] = pause.ToString();
        }

        if (authorizationCodeLifetime is { } codeLifetime)
        {
            configuration["Oidc:AuthorizationCodeLifetime"] = codeLifetime.ToString();
        }

        if (sessionLifetime is { } session)
        {
            configuration["Oidc:SessionLifetime"] = session.ToString();
        }

        if (accessTokenLifetime is { } tokenLifetime)
        {
            configuration["Oidc:AccessTokenLifetime"] = tokenLifetime.ToString();
        }

        if (failedLoginLimit is { } attempts)
        {
            configuration["Identity:Lockout:MaxFailedAccessAttempts"] = attempts.ToString();
        }

        if (lockoutDuration is { } duration)
        {
            configuration["Identity:Lockout:DefaultLockoutTimeSpan"] = duration.ToString();
        }

        if (redisConnectionString is not null)
        {
            configuration["SessionRevocation:RedisConnectionString"] = redisConnectionString;
        }

        if (sharedPostgres is not null)
        {
            configuration["ConnectionStrings:PostgreSql"] = sharedPostgres;
        }
        else if (postgres)
        {
            var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("IDENTITY_TEST_POSTGRES"))
            {
                Pooling = false,
            };
            if (unavailable)
            {
                connection.Host = "127.0.0.1";
                connection.Port = 1;
                connection.Timeout = 2;
            }
            else
            {
                _schema = $"identity_{Guid.NewGuid():N}";
                await ExecutePostgresAsync($"CREATE SCHEMA {_schema}", ct);
                connection.SearchPath = _schema;
            }

            configuration["ConnectionStrings:PostgreSql"] = connection.ConnectionString;
        }
        else
        {
            string path = unavailable ? Path.Combine(_directory.FullName, "missing", "identity.db")
                : Path.Combine(_directory.FullName, "identity.db");
            configuration["ConnectionStrings:Sqlite"] = $"Data Source={path};Pooling=False";
        }

        builder.Configuration.AddInMemoryCollection(configuration);
        builder.Configuration.AddInMemoryCollection(extraConfiguration);
        if (configureOidc is not null)
        {
            builder.Services.Configure(configureOidc);
        }

        if (passwordHasher is not null)
        {
            builder.Services.AddSingleton(passwordHasher);
        }

        if (interceptor is not null)
        {
            if (postgres)
            {
                builder.Services.ConfigureDbContext<PostgresIdentityDatabase>(options => options.AddInterceptors(interceptor));
            }
            else
            {
                builder.Services.ConfigureDbContext<SqliteIdentityDatabase>(options => options.AddInterceptors(interceptor));
            }
        }

        if (mailbox is not null)
        {
            // Program uses TryAdd for the real local adapter so the fixture can fail its boundary.
            builder.Services.TryAddSingleton(mailbox);
        }

        if (revocationStore is not null)
        {
            // AddSessionRevocation skips registration when the port already exists, so the
            // controllable store supplied by a test wins over the configured adapter.
            builder.Services.AddSingleton(revocationStore);
        }

        _app = Program.BuildApp(builder);
        if (!unavailable && sharedPostgres is null)
        {
            await using AsyncServiceScope scope = CreateScope();
            if (initializeDatabase is not null)
            {
                await initializeDatabase(scope.ServiceProvider, ct);
            }
            else
            {
                IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
                await database.Database.MigrateAsync(ct);
            }
        }

        await _app.StartAsync(ct);
        Client = configureLoopback is null ? _app.GetTestClient() : new HttpClient { BaseAddress = new Uri(_app.Urls.Single()) };
        if (production && configureLoopback is null)
        {
            Client.BaseAddress = new Uri("https://gateway.example");
        }
    }

    private static async Task ExecutePostgresAsync(string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("IDENTITY_TEST_POSTGRES"));
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private sealed class AcceptingConfirmationPublisher : IConfirmationPublisher
    {
        public Task<bool> PublishAsync(ConfirmationMail mail, RequestCorrelation correlation,
            CancellationToken ct) => Task.FromResult(true);
    }
}
