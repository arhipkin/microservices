using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Identity.Application.Administration;
using Identity.Application.Authentication;
using Identity.Infrastructure.Authentication;
using Identity.Infrastructure.Configuration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server;

namespace Identity.Infrastructure.Hosting;

public static class AuthenticationServiceCollectionExtensions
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
            .Validate(options => options.AdminAccessTokenLifetime > TimeSpan.Zero,
                "Oidc:AdminAccessTokenLifetime must be positive.")
            .Validate(options => options.SessionLifetime > TimeSpan.Zero,
                "Oidc:SessionLifetime must be positive.")
            .Validate(options => options.Clients.All(client => client.IsValid()),
                "Each Oidc:Clients entry needs a client id and absolute redirect URIs.")
            .Validate(options => options.Clients.Select(client => client.ClientId).Distinct(StringComparer.Ordinal)
                .Count() == options.Clients.Count, "Oidc:Clients must have distinct client ids.")
            .Validate(options => options.AdminClient is null ||
                (options.AdminClient.IsValidConfidentialClient() &&
                 !options.Clients.Any(client => options.IsAdminClient(client.ClientId))),
                "Oidc:AdminClient requires a distinct client id, a secret and HTTPS redirect URIs.")
            .ValidateOnStart();
        services.AddSessionRevocation(config);
        services.AddScoped<IAuthenticationStore, AuthenticationStore>();
        services.AddScoped<SessionCookieEvents>();

        ConfigureSessionCookie(services, development);
        IDataProtectionBuilder protection = services.AddDataProtection();
        // The certificate registration APIs take loaded certificates while composing the host.
        HashSet<string> keyRingPublicKeys = development ? [] : ConfigureDataProtectionKeys(protection, config);
        ConfigureOidc(services, config, development, keyRingPublicKeys);
        return services;
    }

    private static void ConfigureSessionCookie(IServiceCollection services, bool development)
    {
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
        HashSet<string> keyRingPublicKeys)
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
                options.RegisterScopes(OpenIddictConstants.Scopes.OpenId, AdminAccess.Scope);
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
                    ConfigureOidcCertificates(options, config, keyRingPublicKeys);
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

    private static void ConfigureOidcCertificates(OpenIddictServerBuilder server, IConfiguration config,
        HashSet<string> keyRingPublicKeys)
    {
        OidcCertificateOptions certificates = config.GetSection(OidcOptions.SectionName)
            .Get<OidcCertificateOptions>() ?? new();
        var usedKeys = new HashSet<string>(keyRingPublicKeys, StringComparer.Ordinal);
        using var signing = LoadCertificate(certificates.SigningCertificatePath,
            certificates.SigningCertificatePassword, "Oidc:SigningCertificatePath");
        using var encryption = LoadCertificate(certificates.EncryptionCertificatePath,
            certificates.EncryptionCertificatePassword, "Oidc:EncryptionCertificatePath");
        Register(signing, certificate => server.AddSigningCertificate(certificate));
        Register(encryption, certificate => server.AddEncryptionCertificate(certificate));
        for (int i = 0; i < certificates.AdditionalSigningCertificates.Count; i++)
        {
            OidcCertificateEntry entry = certificates.AdditionalSigningCertificates[i];
            using var certificate = LoadCertificate(entry.Path, entry.Password, $"Oidc:AdditionalSigningCertificates:{i}:Path");
            Register(certificate, value => server.AddSigningCertificate(value));
        }
        for (int i = 0; i < certificates.AdditionalEncryptionCertificates.Count; i++)
        {
            OidcCertificateEntry entry = certificates.AdditionalEncryptionCertificates[i];
            using var certificate = LoadCertificate(entry.Path, entry.Password, $"Oidc:AdditionalEncryptionCertificates:{i}:Path");
            Register(certificate, value => server.AddEncryptionCertificate(value));
        }

        string signingThumbprint = signing.Thumbprint;
        string encryptionThumbprint = encryption.Thumbprint;
        // Run after OpenIddict's post-configuration, which orders certificates by expiration.
        // Issuance uses the first credential; validation and JWKS still use the complete sets.
        server.Services.PostConfigure<OpenIddictServerOptions>(options =>
        {
            DateTime now = options.TimeProvider!.GetUtcNow().UtcDateTime;
            PreferActive(options.SigningCredentials, credential => credential.Key, signingThumbprint, now, "Oidc:SigningCertificatePath");
            PreferActive(options.EncryptionCredentials, credential => credential.Key, encryptionThumbprint, now, "Oidc:EncryptionCertificatePath");
        });

        void Register(X509Certificate2 certificate, Action<X509Certificate2> add)
        {
            if (!usedKeys.Add(certificate.GetPublicKeyString()))
            {
                throw new InvalidOperationException("Signing, encryption and Data Protection must use separate keys. OIDC keys must not be duplicated.");
            }

            var retained = new X509Certificate2(certificate);
            try
            {
                add(retained);
            }
            catch
            {
                retained.Dispose();
                throw;
            }
        }
    }

    private static void PreferActive<T>(List<T> credentials, Func<T, SecurityKey> getKey,
        string thumbprint, DateTime now, string setting)
    {
        int index = credentials.FindIndex(credential => getKey(credential) is X509SecurityKey { Certificate: var certificate } &&
            certificate.Thumbprint == thumbprint && now >= certificate.NotBefore.ToUniversalTime() &&
            now < certificate.NotAfter.ToUniversalTime());
        if (index < 0)
        {
            throw new InvalidOperationException($"The active certificate configured via {setting} must be currently valid.");
        }

        if (index > 0)
        {
            T active = credentials[index];
            credentials.RemoveAt(index);
            credentials.Insert(0, active);
        }
    }

    private static HashSet<string> ConfigureDataProtectionKeys(IDataProtectionBuilder protection, IConfiguration config)
    {
        KeyRingOptions options = config.GetSection(KeyRingOptions.SectionName)
            .Get<KeyRingOptions>(binder => binder.ErrorOnUnknownConfiguration = true) ?? new();
        string deployment = Require(options.ApplicationName, "DataProtection:ApplicationName");
        using var certificate = LoadKeyRingCertificate(options.CertificatePath, options.CertificatePassword,
            "DataProtection:CertificatePath");

        // The element encryptor and its decryption options retain the configured certificate for the process lifetime.
        protection.SetApplicationName(deployment)
            .PersistKeysToDbContext<IdentityDatabase>()
            .ProtectKeysWithCertificate(new X509Certificate2(certificate));

        var publicKeys = new HashSet<string>(StringComparer.Ordinal) { certificate.GetPublicKeyString() };
        for (int i = 0; i < options.DecryptionCertificates.Count; i++)
        {
            KeyRingCertificateOptions entry = options.DecryptionCertificates[i];
            using var reader = LoadKeyRingCertificate(entry.Path, entry.Password, $"DataProtection:DecryptionCertificates:{i}:Path");
            protection.UnprotectKeysWithAnyCertificate(new X509Certificate2(reader));
            publicKeys.Add(reader.GetPublicKeyString());
        }

        return publicKeys;
    }

    private static X509Certificate2 LoadKeyRingCertificate(string? path, string? password, string setting)
    {
        var certificate = LoadCertificate(path, password, setting);
        using RSA? privateKey = certificate.GetRSAPrivateKey();
        if (privateKey is null)
        {
            certificate.Dispose();
            throw new InvalidOperationException($"The certificate configured via {setting} must include an RSA private key.");
        }

        return certificate;
    }

    private static X509Certificate2 LoadCertificate(string? path, string? password, string key) =>
        X509CertificateLoader.LoadPkcs12FromFile(Require(path, key), password, X509KeyStorageFlags.EphemeralKeySet);

    private static string Require(string? value, string key) => string.IsNullOrWhiteSpace(value)
        ? throw new InvalidOperationException($"{key} is required outside Development.")
        : value;
}
