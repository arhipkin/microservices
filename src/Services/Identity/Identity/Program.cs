using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Identity.Api.Authentication;
using Identity.Api.Middleware;
using Identity.Api.Problems;
using Identity.Application.Authentication;
using Identity.Application.Confirmation;
using Identity.Application.Registration;
using Identity.Infrastructure.Authentication;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Confirmation;
using Identity.Infrastructure.Mail;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Registration;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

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

        builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
        ConfigureOptions(services, development);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IRegistrationStore, RegistrationStore>();
        services.AddScoped<RegisterAccount>();
        services.AddScoped<ConfirmationRequestFactory>();
        services.AddScoped<IResendConfirmationStore, ResendConfirmationStore>();
        services.AddScoped<ResendConfirmation>();
        services.AddScoped<IEmailConfirmationStore, EmailConfirmationStore>();
        services.AddScoped<ConfirmEmailAccount>();
        services.AddScoped<IAuthenticationStore, AuthenticationStore>();
        services.AddScoped<SessionCookieEvents>();

        ConfigureDatabase(services, config, development);
        ConfigureAuthentication(services, development);
        ConfigureOidc(services, config, development);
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
        }).AddRoles<IdentityRole>().AddEntityFrameworkStores<IdentityDatabase>().AddDefaultTokenProviders();
        services.AddOptions<DataProtectionTokenProviderOptions>()
            .Configure<IOptions<ConfirmationOptions>>((tokenOptions, confirmationOptions) =>
                tokenOptions.TokenLifespan = confirmationOptions.Value.Lifetime);

        if (development)
        {
            services.TryAddSingleton<IConfirmationMailbox>(sp =>
            {
                string? configured = sp.GetRequiredService<IOptions<DevelopmentMailboxOptions>>().Value.Directory;
                string directory = string.IsNullOrWhiteSpace(configured)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "microservices", "identity-mailbox")
                    : configured;
                return new DevelopmentMailbox(Path.GetFullPath(directory));
            });
            services.AddHostedService<ConfirmationDispatcher>();
            services.AddOpenApi();
        }

        services.AddControllers().ConfigureApiBehaviorOptions(options =>
        {
            options.SuppressMapClientErrors = true;
            options.InvalidModelStateResponseFactory = _ =>
                ApiProblem.Result(400, "invalid_input", "Некорректное тело запроса.");
        });
        services.AddExceptionHandler<ApiExceptionHandler>();
        services.AddProblemDetails();
        services.AddHealthChecks().AddCheck<DatabaseReadiness>("identity-database", tags: ["ready"]);

        WebApplication app = builder.Build();
        app.UseMiddleware<RequestCorrelationMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages(async context =>
        {
            HttpContext http = context.HttpContext;
            if (http.Request.Path.StartsWithSegments("/identity"))
            {
                bool clientError = http.Response.StatusCode is >= 400 and < 500;
                await ApiProblem.WriteAsync(http,
                    clientError ? "invalid_input" : "internal_error",
                    clientError ? "Некорректный запрос." : "Не удалось обработать запрос.",
                    http.RequestAborted);
            }
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        if (development)
        {
            app.MapOpenApi();
        }

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
        return app;
    }

    private static void ConfigureOptions(IServiceCollection services, bool development)
    {
        services.AddOptions<RegistrationOptions>()
            .BindConfiguration(RegistrationOptions.SectionName)
            .ValidateOnStart();
        services.AddOptions<ConfirmationOptions>()
            .BindConfiguration(ConfirmationOptions.SectionName)
            .Validate(options => ConfirmationOptions.IsGatewayOrigin(options.GatewayOrigin, development),
                "Confirmation:GatewayOrigin must be an absolute Gateway origin (HTTPS outside Development).")
            .Validate(options => options.Lifetime > TimeSpan.Zero, "Confirmation:Lifetime must be positive.")
            .Validate(options => options.ResendPause >= TimeSpan.Zero, "Confirmation:ResendPause must not be negative.")
            .ValidateOnStart();
        services.AddOptions<DevelopmentMailboxOptions>()
            .BindConfiguration(DevelopmentMailboxOptions.SectionName)
            .ValidateOnStart();
        services.AddOptions<OidcOptions>()
            .BindConfiguration(OidcOptions.SectionName)
            .Validate(options => OidcOptions.IsPublicOrigin(options.Issuer, development),
                "Oidc:Issuer must be an absolute public origin (HTTPS outside Development).")
            .Validate(options => options.AuthorizationCodeLifetime > TimeSpan.Zero,
                "Oidc:AuthorizationCodeLifetime must be positive.")
            .Validate(options => options.AccessTokenLifetime > TimeSpan.Zero,
                "Oidc:AccessTokenLifetime must be positive.")
            .Validate(options => options.SessionLifetime > TimeSpan.Zero,
                "Oidc:SessionLifetime must be positive.")
            .Validate(options => options.Clients.All(client => client.IsValid()),
                "Each Oidc:Clients entry needs a client id and absolute redirect URIs.")
            .ValidateOnStart();
        services.AddSingleton(sp => new RegistrationPolicy(
            sp.GetRequiredService<IOptions<RegistrationOptions>>().Value.Enabled));
        services.AddSingleton(sp =>
        {
            ConfirmationOptions options = sp.GetRequiredService<IOptions<ConfirmationOptions>>().Value;
            string origin = options.GatewayOrigin
                ?? throw new InvalidOperationException("Confirmation:GatewayOrigin is required.");
            return new ConfirmationSettings(new Uri(origin), options.Lifetime, options.ResendPause);
        });
    }

    private static void ConfigureAuthentication(IServiceCollection services, bool development)
    {
        services.AddAntiforgery(options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });
        services.AddAuthentication(options =>
            {
                options.DefaultScheme = IdentitySessionDefaults.Scheme;
                options.DefaultAuthenticateScheme = IdentitySessionDefaults.Scheme;
                options.DefaultChallengeScheme = IdentitySessionDefaults.Scheme;
                options.DefaultSignInScheme = IdentitySessionDefaults.Scheme;
            })
            .AddCookie(IdentitySessionDefaults.Scheme, options =>
            {
                options.LoginPath = "/identity/login";
                options.ReturnUrlParameter = "returnUrl";
                options.Cookie.Name = "identity.session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.SlidingExpiration = false;
                options.EventsType = typeof(SessionCookieEvents);
            });
        services.AddOptions<CookieAuthenticationOptions>(IdentitySessionDefaults.Scheme)
            .Configure<IOptions<OidcOptions>>((cookie, oidc) =>
            {
                cookie.ExpireTimeSpan = oidc.Value.SessionLifetime;
                cookie.SlidingExpiration = false;
            });
    }

    private static void ConfigureOidc(IServiceCollection services, IConfiguration config, bool development)
    {
        OidcOptions oidc = config.GetSection(OidcOptions.SectionName).Get<OidcOptions>() ?? new OidcOptions();
        if (!OidcOptions.IsPublicOrigin(oidc.Issuer, development))
        {
            throw new InvalidOperationException(
                "Oidc:Issuer must be an absolute public origin (HTTPS outside Development).");
        }

        services.AddOpenIddict()
            .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<IdentityDatabase>())
            .AddServer(options =>
            {
                options.SetIssuer(oidc.Issuer!);
                options.SetAuthorizationEndpointUris("connect/authorize");
                options.SetTokenEndpointUris("connect/token");
                options.SetUserInfoEndpointUris("connect/userinfo");
                options.AllowAuthorizationCodeFlow();
                options.RequireProofKeyForCodeExchange();
                options.RegisterScopes(OpenIddictConstants.Scopes.OpenId);
                options.SetAuthorizationCodeLifetime(oidc.AuthorizationCodeLifetime);
                options.SetAccessTokenLifetime(oidc.AccessTokenLifetime);
                options.AddEphemeralEncryptionKey();
                options.AddEphemeralSigningKey();
                var aspnet = options.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableUserInfoEndpointPassthrough();
                if (development)
                {
                    // Locally Identity is reached over HTTP; production terminates HTTPS at the edge and between services.
                    aspnet.DisableTransportSecurityRequirement();
                }

                options.AddEventHandler(AuthorizationCodeSessionHandler.Descriptor);
                options.AddEventHandler(DiscoveryMetadataHandler.Descriptor);
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
            });
        services.AddHostedService<OpenIddictClientSeeder>();
    }

    private static void ConfigureDatabase(IServiceCollection services, IConfiguration config, bool development)
    {
        DatabaseOptions database = config.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new();
        string provider = database.Provider ?? (development ? "Sqlite" : "PostgreSql");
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
        KeyRingOptions options = config.GetSection(KeyRingOptions.SectionName).Get<KeyRingOptions>()
            ?? new KeyRingOptions();
        string deployment = Require(options.ApplicationName, "DataProtection:ApplicationName");
        string path = Require(options.CertificatePath, "DataProtection:CertificatePath");
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, options.CertificatePassword,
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

    private static string Require(string? value, string key)
    {
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"{key} is required outside Development.")
            : value;
    }
}
