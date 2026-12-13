using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Gateway.IntegrationTests;

public sealed class ProductionTransportTests
{
    [Fact]
    public async Task ProductionStart_RejectsHttpUpstream()
    {
        var builder = WebApplication.CreateBuilder([
            "--environment", "Production",
            "--Identity:Address", "http://identity.example",
        ]);
        var error = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var app = Program.BuildApp(builder);
            await app.StartAsync();
        });
        Assert.Contains("Identity:Address must be an absolute HTTPS origin", error.Message);
    }

    [Fact]
    public async Task ProductionRequest_RejectsHttpEvenWithForwardedHttpsHeader()
    {
        await using WebApplication app = Program.BuildApp(WebApplication.CreateBuilder([
            "--environment", "Production",
            "--urls", "http://127.0.0.1:0",
            "--Identity:Address", "https://identity.example",
            .. GatewayFixture.RateLimitArguments(),
        ]));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/openid-configuration");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        string correlationId = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.True(Guid.TryParseExact(correlationId, "D", out _));
    }

    [Fact]
    public async Task ProductionRequest_ProxiesOverHttpsOnBothConnections()
    {
        using X509Certificate2 certificate = CreateLoopbackCertificate();
        var identityBuilder = WebApplication.CreateBuilder();
        identityBuilder.WebHost.ConfigureKestrel(options =>
            options.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(certificate)));
        await using WebApplication identity = identityBuilder.Build();
        identity.MapGet("/.well-known/openid-configuration", (HttpContext context) =>
            $"{context.Request.Scheme}/{context.Request.Headers["X-Forwarded-Proto"]}");
        await identity.StartAsync();

        var gatewayBuilder = WebApplication.CreateBuilder([
            "--environment", "Production",
            "--Identity:Address", identity.Urls.Single(),
            .. GatewayFixture.RateLimitArguments(),
        ]);
        gatewayBuilder.WebHost.ConfigureKestrel(options =>
            options.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(certificate)));
        // Trust the fixture certificate only in the test's two HTTP clients.
        await using WebApplication gateway = Program.BuildApp(gatewayBuilder, proxy =>
            proxy.ConfigureHttpClient((_, handler) =>
                handler.SslOptions.CertificateChainPolicy = TrustFixtureCertificate(certificate)));
        await gateway.StartAsync();

        using var client = new HttpClient(new SocketsHttpHandler
        {
            SslOptions = new SslClientAuthenticationOptions
            {
                CertificateChainPolicy = TrustFixtureCertificate(certificate),
            },
        })
        {
            BaseAddress = new Uri(gateway.Urls.Single()),
        };

        using HttpResponseMessage response = await client.GetAsync("/.well-known/openid-configuration");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("https/https", await response.Content.ReadAsStringAsync());
    }

    private static X509Certificate2 CreateLoopbackCertificate()
    {
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Gateway Integration Test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return request.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(1));
    }

    private static X509ChainPolicy TrustFixtureCertificate(X509Certificate2 certificate)
    {
        return new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            CustomTrustStore = { certificate },
        };
    }
}
