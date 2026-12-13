using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Gateway.IntegrationTests;

public sealed class GatewayFixture : IAsyncLifetime
{
    private const string Loopback = "http://127.0.0.1:0";
    private WebApplication? _identity;
    private WebApplication? _gateway;
    private readonly int _permitLimit;
    private readonly string? _knownProxy;
    private readonly TimeSpan? _window;

    public GatewayFixture() : this(100) { }

    internal GatewayFixture(int permitLimit, string? knownProxy = null, TimeSpan? window = null)
    {
        _permitLimit = permitLimit;
        _knownProxy = knownProxy;
        _window = window;
    }

    internal static string[] RateLimitArguments(int permits = 100, TimeSpan? window = null) =>
        new[] { "register", "login", "resend-confirmation" }.SelectMany(policy => new[]
        {
            $"--Gateway:RateLimits:{policy}:PermitLimit={permits}",
            $"--Gateway:RateLimits:{policy}:Window={window ?? TimeSpan.FromMinutes(10):c}",
        }).ToArray();

    internal HttpClient Client { get; } = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    });

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(["--urls", Loopback]);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        _identity = builder.Build();
        _identity.Run(async context =>
        {
            // Every path and method is reachable on this upstream, including the internal API.
            context.Response.Headers["X-Test-Upstream"] = "identity";
            context.Response.Headers["X-Correlation-ID"] = "upstream-value";

            if (context.Request.Path == "/connect/userinfo")
            {
                context.Response.Headers.AccessControlAllowOrigin = "https://identity.example";
                context.Response.Headers.AccessControlAllowCredentials = "true";
                context.Response.Headers.AccessControlExposeHeaders = "X-Test-Upstream";
                if (context.Request.Headers.Authorization != "Bearer test-token")
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
            }

            if (context.Request.Path == "/identity/login" && HttpMethods.IsPost(context.Request.Method))
            {
                using var reader = new StreamReader(context.Request.Body);
                string form = await reader.ReadToEndAsync(context.RequestAborted);
                context.Response.Headers["X-Test-Form"] = form;
                context.Response.Headers.SetCookie = "identity=test-session; Path=/; HttpOnly";
                context.Response.Redirect("/connect/authorize?state=test");
                return;
            }

            await context.Response.WriteAsJsonAsync(new
            {
                method = context.Request.Method,
                pathAndQuery = $"{context.Request.Path}{context.Request.QueryString}",
                forwardedHost = context.Request.Headers["X-Forwarded-Host"].ToString(),
                forwardedProto = context.Request.Headers["X-Forwarded-Proto"].ToString(),
                correlationId = context.Request.Headers["X-Correlation-ID"].ToString(),
            }, context.RequestAborted);
        });
        await _identity.StartAsync();

        _gateway = Program.BuildApp(WebApplication.CreateBuilder([
            "--environment", "Development",
            "--urls", Loopback,
            "--Identity:Address", _identity.Urls.Single(),
            "--Logging:LogLevel:Default", "Warning",
            .. RateLimitArguments(_permitLimit, _window),
            .. (_knownProxy is not null ? new[] { $"--Gateway:Forwarding:KnownProxies:0={_knownProxy}" } : []),
        ]));
        await _gateway.StartAsync();
        Client.BaseAddress = new Uri(_gateway.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        if (_gateway is not null)
        {
            await _gateway.DisposeAsync();
        }

        if (_identity is not null)
        {
            await _identity.DisposeAsync();
        }
    }
}
