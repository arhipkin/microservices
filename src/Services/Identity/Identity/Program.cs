using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Identity.Api;
using Identity.Application;
using Identity.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Identity;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        await using WebApplication app = BuildApp(WebApplication.CreateBuilder(args));
        await app.RunAsync();
    }

    internal static WebApplication BuildApp(WebApplicationBuilder builder)
    {
        IServiceCollection services = builder.Services;
        IConfiguration config = builder.Configuration;
        bool development = builder.Environment.IsDevelopment();
        ConfirmationSettings confirmation = ReadConfirmationSettings(config, development);

        builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
        services.AddSingleton(confirmation);
        services.AddSingleton(new RegistrationPolicy(config.GetValue<bool>("Registration:Enabled")));
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddScoped<IRegistrationStore, RegistrationStore>();
        services.AddScoped(sp => new RegisterAccount(sp.GetRequiredService<RegistrationPolicy>(), sp.GetRequiredService<IRegistrationStore>()));

        ConfigureDatabase(services, config, development);
        IDataProtectionBuilder protection = services.AddDataProtection();
        if (!development)
        {
            ConfigureProductionKeys(protection, config);
        }

        services.AddIdentityCore<IdentityUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.User.AllowedUserNameCharacters = string.Empty; // The login is an email, validated by the registration use case.
            options.SignIn.RequireConfirmedEmail = true;
        }).AddUserStore<RegistrationUserStore>().AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = confirmation.Lifetime);

        if (development)
        {
            string directory = config["DevelopmentMailbox:Directory"] ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "microservices", "identity-mailbox");
            services.TryAddSingleton<IConfirmationMailbox>(new DevelopmentMailbox(Path.GetFullPath(directory)));
            services.AddHostedService<ConfirmationDispatcher>();
        }

        services.AddControllers().ConfigureApiBehaviorOptions(options =>
        {
            options.SuppressMapClientErrors = true;
            options.InvalidModelStateResponseFactory = _ =>
                RegistrationProblems.Result(400, "invalid_input", "Некорректное тело запроса.");
        });
        services.AddHealthChecks().AddCheck<DatabaseReadiness>("identity-database", tags: ["ready"]);

        WebApplication app = builder.Build();
        app.UseMiddleware<RequestCorrelationMiddleware>();
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            ExceptionHandler = RegistrationProblems.WriteFrameworkErrorAsync,
            StatusCodeSelector = error => error is BadHttpRequestException badRequest ? badRequest.StatusCode : 500,
        });
        app.UseStatusCodePages(context => RegistrationProblems.WriteFrameworkErrorAsync(context.HttpContext));
        app.MapControllers();
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
        return app;
    }

    private static ConfirmationSettings ReadConfirmationSettings(IConfiguration config, bool development)
    {
        if (!Uri.TryCreate(config["Confirmation:GatewayOrigin"], UriKind.Absolute, out Uri? origin)
            || (origin.Scheme != Uri.UriSchemeHttps && !(development && origin.Scheme == Uri.UriSchemeHttp))
            || origin.PathAndQuery != "/" || origin.Fragment.Length != 0 || origin.UserInfo.Length != 0)
        {
            throw new InvalidOperationException("Confirmation:GatewayOrigin must be an absolute Gateway origin (HTTPS outside Development).");
        }

        TimeSpan lifetime = config.GetValue("Confirmation:Lifetime", TimeSpan.FromHours(24));
        if (lifetime <= TimeSpan.Zero)
        {
            throw new InvalidOperationException("Confirmation:Lifetime must be positive.");
        }

        return new ConfirmationSettings(origin, lifetime);
    }

    private static void ConfigureDatabase(IServiceCollection services, IConfiguration config, bool development)
    {
        string provider = config["Database:Provider"] ?? (development ? "Sqlite" : "PostgreSql");
        string connection = config.GetConnectionString(provider) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"ConnectionStrings:{provider} is required.");
        switch (provider)
        {
            case "Sqlite" when development:
                services.AddDbContext<IdentityDatabase, SqliteIdentityDatabase>(options => options.UseSqlite(connection));
                break;
            case "PostgreSql":
                services.AddDbContext<IdentityDatabase, PostgresIdentityDatabase>(options => options.UseNpgsql(connection));
                break;
            default:
                throw new InvalidOperationException("Database:Provider must be PostgreSql, or Sqlite in Development.");
        }
    }

    private static void ConfigureProductionKeys(IDataProtectionBuilder protection, IConfiguration config)
    {
        string deployment = config["DataProtection:ApplicationName"] is { Length: > 0 } name
            ? name
            : throw new InvalidOperationException("DataProtection:ApplicationName is required outside Development.");
        string path = config["DataProtection:CertificatePath"] is { Length: > 0 } certificatePath
            ? certificatePath
            : throw new InvalidOperationException("DataProtection:CertificatePath is required outside Development.");
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, config["DataProtection:CertificatePassword"],
            X509KeyStorageFlags.EphemeralKeySet);
        using RSA? privateKey = certificate.GetRSAPrivateKey();
        if (privateKey is null)
        {
            throw new InvalidOperationException("The Data Protection certificate must include an RSA private key.");
        }

        // The element encryptor and its decryption options retain the configured certificate for the process lifetime.
        protection.SetApplicationName(deployment)
            .PersistKeysToDbContext<IdentityDatabase>()
            .ProtectKeysWithCertificate(new X509Certificate2(certificate));
    }
}
