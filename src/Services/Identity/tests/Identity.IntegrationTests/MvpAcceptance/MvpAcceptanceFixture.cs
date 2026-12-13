using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Identity.Application.Authentication;
using Identity.Infrastructure.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Yarp.ReverseProxy.Forwarder;

namespace Identity.IntegrationTests;

internal sealed class MvpAcceptanceFixture : IAsyncDisposable
{
    private const string UpstreamHost = "identity.test";
    private readonly X509Certificate2 _certificate = CreateCertificate();
    private WebApplication? _gateway;
    private IdentityFixture? _identity;

    public const string AdminClientId = "mvp-acceptance-admin";
    public const string AdminCallback = "https://admin.example/callback";

    public Uri GatewayAddress { get; private set; } = null!;
    public Uri IdentityAddress => Identity.Client.BaseAddress!;
    public IdentityFixture Identity => _identity ?? throw new InvalidOperationException("Identity has not started.");
    public string AdminSecret { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public GatewayCorrelationTests.CorrelatedLogCapture IdentityLogs { get; } =
        new("Identity.Api.Middleware.RequestCorrelationMiddleware");
    public DatabaseConnectionFault DatabaseFault { get; } = new();
    public RedisConnectionFault RedisFault { get; } = new();

    public static async Task<MvpAcceptanceFixture> StartAsync(CancellationToken ct)
    {
        var fixture = new MvpAcceptanceFixture();
        try
        {
            await fixture.StartHostsAsync(ct);
            return fixture;
        }
        catch
        {
            await fixture.DisposeAsync();
            throw;
        }
    }

    private async Task StartHostsAsync(CancellationToken ct)
    {
        var gatewayBuilder = WebApplication.CreateBuilder([
            "--environment", "Development",
            $"--Identity:Address=https://{UpstreamHost}",
            "--Gateway:Forwarding:KnownProxies:0=127.0.0.1",
            "--Gateway:RateLimits:register:PermitLimit=2",
            "--Gateway:RateLimits:login:PermitLimit=10",
            "--Gateway:RateLimits:resend-confirmation:PermitLimit=1",
            "--Gateway:RateLimits:register:Window=00:05:00",
            "--Gateway:RateLimits:login:Window=00:05:00",
            "--Gateway:RateLimits:resend-confirmation:Window=00:05:00",
        ]);
        gatewayBuilder.Logging.AddFilter<ConsoleLoggerProvider>(level => level >= LogLevel.Warning);
        ListenOnLoopback(gatewayBuilder);
        _gateway = Gateway.Program.BuildApp(gatewayBuilder, proxy => proxy.ConfigureHttpClient((_, handler) =>
        {
            handler.UseProxy = false;
            handler.SslOptions.CertificateChainPolicy = TrustFixtureCertificate();
            // Both ports are assigned by Kestrel. Resolve the test hostname to Identity's
            // listener once it starts, so Identity can use the actual Gateway origin as issuer.
            handler.ConnectCallback = async (context, token) =>
            {
                if (context.DnsEndPoint.Host != UpstreamHost)
                {
                    throw new InvalidOperationException("Unexpected upstream hostname.");
                }

                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(IPAddress.Loopback, IdentityAddress.Port, token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            };
        }));
        await _gateway.StartAsync(ct);
        GatewayAddress = new Uri(_gateway.Urls.Single());
        string origin = GatewayAddress.GetLeftPart(UriPartial.Authority);

        _identity = await IdentityFixture.CreateAsync(ct, interceptor: DatabaseFault, sqliteOnly: true,
            extraConfiguration: new Dictionary<string, string?>
            {
                ["Confirmation:GatewayOrigin"] = origin,
                ["ConfirmationKafka:Enabled"] = "false",
                ["Oidc:Issuer"] = origin,
                ["Oidc:AdminClient:ClientId"] = AdminClientId,
                ["Oidc:AdminClient:RedirectUris:0"] = AdminCallback,
                ["Oidc:AdminClient:ClientSecret"] = AdminSecret,
            }, configureLoopback: builder =>
            {
                ListenOnLoopback(builder);
                builder.Logging.AddFilter<ConsoleLoggerProvider>(level => level >= LogLevel.Warning);
                builder.Logging.AddProvider(IdentityLogs);
                builder.Services.AddSingleton<IRedisConnection>(RedisFault);
                builder.Services.AddSingleton<ISessionRevocationStore, RedisSessionRevocationStore>();
            });
    }

    public HttpClient CreateClient(Uri address, bool useCookies = false) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = useCookies,
        UseProxy = false,
        SslOptions = new SslClientAuthenticationOptions { CertificateChainPolicy = TrustFixtureCertificate() },
    }) { BaseAddress = address };

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_gateway is not null)
            {
                await _gateway.DisposeAsync();
            }
        }
        finally
        {
            try
            {
                if (_identity is not null)
                {
                    await _identity.DisposeAsync();
                }
            }
            finally
            {
                IdentityLogs.Dispose();
                _certificate.Dispose();
            }
        }
    }

    private void ListenOnLoopback(WebApplicationBuilder builder) => builder.WebHost.ConfigureKestrel(options =>
        options.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(_certificate)));

    private X509ChainPolicy TrustFixtureCertificate() => new()
    {
        TrustMode = X509ChainTrustMode.CustomRootTrust,
        CustomTrustStore = { _certificate },
    };

    private static X509Certificate2 CreateCertificate()
    {
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest("CN=MVP Acceptance", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        names.AddDnsName(UpstreamHost);
        request.CertificateExtensions.Add(names.Build());
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return request.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(1));
    }

    internal sealed class DatabaseConnectionFault : DbConnectionInterceptor
    {
        public volatile bool Unavailable;

        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData,
            InterceptionResult result) => CheckAvailability(result);

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection,
            ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(CheckAvailability(result));

        private InterceptionResult CheckAvailability(InterceptionResult result) => Unavailable
            ? throw new SqliteException("Simulated failure opening the acceptance SQLite database.", 14) // SQLITE_CANTOPEN
            : result;
    }

    internal sealed class RedisConnectionFault : IRedisConnection
    {
        private readonly ConcurrentDictionary<string, byte> _markers = new();

        public volatile bool Unavailable;

        public Task<bool> StringSetAsync(string key, string value, TimeSpan expiry, CancellationToken ct) => Unavailable
            ? Task.FromException<bool>(new IOException("Simulated Redis outage."))
            : Task.FromResult(_markers.TryAdd(key, 0));

        public Task<bool> KeyExistsAsync(string key, CancellationToken ct) => Unavailable
            ? Task.FromException<bool>(new IOException("Simulated Redis outage."))
            : Task.FromResult(_markers.ContainsKey(key));
    }
}
