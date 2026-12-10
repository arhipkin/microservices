using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Identity.Api.Authentication;
using Identity.Api.Logout;
using Identity.Application.Authentication;
using Identity.Infrastructure.Authentication;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;

namespace Identity.Hosting;

internal static class AuthenticationServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityAuthentication(this IServiceCollection services, IConfiguration config,
        bool development)
    {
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
            .Validate(options => options.Clients.Select(client => client.ClientId).Distinct(StringComparer.Ordinal)
                .Count() == options.Clients.Count, "Oidc:Clients must have distinct client ids.")
            .ValidateOnStart();
        services.AddSessionRevocation(config);
        services.AddScoped<IAuthenticationStore, AuthenticationStore>();
        services.AddScoped<SessionCookieEvents>();

        ConfigureSessionCookie(services, development);
        IDataProtectionBuilder protection = services.AddDataProtection();
        // The certificate registration APIs take loaded certificates while composing the host.
        string? keyRingPublicKey = development ? null : ConfigureProductionKeys(protection, config);
        ConfigureOidc(services, config, development, keyRingPublicKey);
        return services;
    }

    private static void ConfigureSessionCookie(IServiceCollection services, bool development)
    {
        services.AddSingleton<LoginFlow>();
        services.AddSingleton<LogoutSessionToken>();
        services.AddSingleton<IAntiforgeryAdditionalDataProvider>(sp => sp.GetRequiredService<LoginFlow>());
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

    private static void ConfigureOidc(IServiceCollection services, IConfiguration config, bool development,
        string? keyRingPublicKey)
    {
        services.AddOpenIddict()
            .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<IdentityDatabase>())
            .AddServer(options =>
            {
                options.SetAuthorizationEndpointUris("connect/authorize");
                options.SetTokenEndpointUris("connect/token");
                options.SetUserInfoEndpointUris("connect/userinfo");
                options.AllowAuthorizationCodeFlow();
                options.RequireProofKeyForCodeExchange();
                options.Configure(settings => settings.CodeChallengeMethods.Remove(OpenIddictConstants.CodeChallengeMethods.Plain));
                options.RegisterScopes(OpenIddictConstants.Scopes.OpenId);
                var aspnet = options.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableUserInfoEndpointPassthrough();
                if (development)
                {
                    options.AddEphemeralEncryptionKey();
                    options.AddEphemeralSigningKey();
                    // Locally Identity is reached over HTTP; production terminates HTTPS at the edge and between services.
                    aspnet.DisableTransportSecurityRequirement();
                }
                else
                {
                    OidcCertificateOptions certificates = config.GetSection(OidcOptions.SectionName)
                        .Get<OidcCertificateOptions>() ?? new();
                    using X509Certificate2 signing = LoadCertificate(certificates.SigningCertificatePath,
                        certificates.SigningCertificatePassword, "Oidc:SigningCertificatePath");
                    using X509Certificate2 encryption = LoadCertificate(certificates.EncryptionCertificatePath,
                        certificates.EncryptionCertificatePassword, "Oidc:EncryptionCertificatePath");
                    if (new[] { signing.GetPublicKeyString(), encryption.GetPublicKeyString(), keyRingPublicKey }
                        .Distinct(StringComparer.Ordinal).Count() != 3)
                    {
                        throw new InvalidOperationException("Signing, encryption and Data Protection must use separate keys.");
                    }

                    options.AddSigningCertificate(new X509Certificate2(signing));
                    options.AddEncryptionCertificate(new X509Certificate2(encryption));
                }

                options.AddEventHandler(TrustedOidcClientHandler.AuthorizationDescriptor);
                options.AddEventHandler(TrustedOidcClientHandler.TokenDescriptor);
                options.AddEventHandler(AuthorizationCodeSessionHandler.Descriptor);
                options.AddEventHandler(AuthorizationCodeSessionHandler.AccessTokenDescriptor);
                options.AddEventHandler(RevokedSessionValidationHandler.Descriptor);
                options.AddEventHandler(DiscoveryMetadataHandler.Descriptor);
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
            });

        services.AddOptions<OpenIddictServerOptions>()
            .Configure<IOptions<OidcOptions>>((server, oidc) =>
            {
                server.Issuer = new Uri(oidc.Value.Issuer!);
                server.AuthorizationCodeLifetime = oidc.Value.AuthorizationCodeLifetime;
                server.AccessTokenLifetime = oidc.Value.AccessTokenLifetime;
            })
            .ValidateOnStart();
        services.AddHostedService<OpenIddictClientSeeder>();
    }

    private static string ConfigureProductionKeys(IDataProtectionBuilder protection, IConfiguration config)
    {
        KeyRingOptions options = config.GetSection(KeyRingOptions.SectionName).Get<KeyRingOptions>() ?? new();
        string deployment = Require(options.ApplicationName, "DataProtection:ApplicationName");
        using var certificate = LoadCertificate(options.CertificatePath, options.CertificatePassword,
            "DataProtection:CertificatePath");
        using RSA? privateKey = certificate.GetRSAPrivateKey();
        if (privateKey is null)
        {
            throw new InvalidOperationException("The Data Protection certificate must include an RSA private key.");
        }

        // The element encryptor and its decryption options retain the configured certificate for the process lifetime.
        protection.SetApplicationName(deployment)
            .PersistKeysToDbContext<IdentityDatabase>()
            .ProtectKeysWithCertificate(new X509Certificate2(certificate));
        return certificate.GetPublicKeyString();
    }

    private static X509Certificate2 LoadCertificate(string? path, string? password, string key) =>
        X509CertificateLoader.LoadPkcs12FromFile(Require(path, key), password, X509KeyStorageFlags.EphemeralKeySet);

    private static string Require(string? value, string key) => string.IsNullOrWhiteSpace(value)
        ? throw new InvalidOperationException($"{key} is required outside Development.")
        : value;
}
