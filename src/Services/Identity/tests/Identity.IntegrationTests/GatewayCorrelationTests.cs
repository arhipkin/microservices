using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class GatewayCorrelationTests
{
    [Theory]
    [InlineData("ABCDEF01-2345-6789-ABCD-EF0123456789", true)]
    [InlineData(null, false)]
    [InlineData("not-a-uuid", false)]
    [InlineData("00000000-0000-0000-0000-000000000000-extra", false)]
    public async Task Discovery_ConnectsBothServicesLogsByCorrelationIdAndContinuesTheTrace(string? supplied, bool valid)
    {
        const string traceId = "1234567890abcdef1234567890abcdef";
        const string clientSpanId = "1234567890abcdef";
        const string traceState = "example=value";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var identityLogs = new CorrelatedLogCapture("Identity.Api.Middleware.RequestCorrelationMiddleware");
        await using IdentityFixture identity = await IdentityFixture.CreateAsync(timeout.Token,
            configureLoopback: builder => builder.Logging.AddProvider(identityLogs));

        using var gatewayLogs = new CorrelatedLogCapture("Gateway.Correlation.CorrelationIdMiddleware");
        var gatewayBuilder = WebApplication.CreateBuilder([
            "--environment", "Development",
            "--urls", "http://127.0.0.1:0",
            $"--Identity:Address={identity.Client.BaseAddress}",
            "--Gateway:RateLimits:register:PermitLimit=10",
            "--Gateway:RateLimits:login:PermitLimit=10",
            "--Gateway:RateLimits:resend-confirmation:PermitLimit=10",
            "--Gateway:RateLimits:register:Window=00:01:00",
            "--Gateway:RateLimits:login:Window=00:01:00",
            "--Gateway:RateLimits:resend-confirmation:Window=00:01:00",
        ]);
        gatewayBuilder.Logging.AddProvider(gatewayLogs);
        await using WebApplication gateway = Gateway.Program.BuildApp(gatewayBuilder);
        await gateway.StartAsync(timeout.Token);

        using var client = new HttpClient(new SocketsHttpHandler { ActivityHeadersPropagator = null })
        {
            BaseAddress = new Uri(gateway.Urls.Single()),
        };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/openid-configuration");
        request.Headers.Add("traceparent", $"00-{traceId}-{clientSpanId}-01");
        request.Headers.Add("tracestate", traceState);
        if (supplied is not null)
        {
            request.Headers.Add("X-Correlation-ID", supplied);
        }

        using HttpResponseMessage response = await client.SendAsync(request, timeout.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string effective = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.True(Guid.TryParseExact(effective, "D", out _));
        if (valid)
        {
            Assert.Equal(supplied, effective);
        }
        else
        {
            Assert.NotEqual(supplied, effective);
        }

        LogContext edge = Assert.Single(gatewayLogs.Entries);
        LogContext downstream = Assert.Single(identityLogs.Entries);
        Assert.Equal(effective, edge.CorrelationId);
        Assert.Equal(effective, downstream.CorrelationId);
        Assert.Equal(traceId, edge.TraceId);
        Assert.Equal(traceId, downstream.TraceId);
        Assert.NotEqual(Guid.Parse(effective).ToString("N"), downstream.TraceId);
        Assert.Equal(traceState, edge.TraceState);
        Assert.Equal(traceState, downstream.TraceState);
        Assert.Equal(clientSpanId, edge.ParentSpanId);
        Assert.NotEqual(clientSpanId, downstream.ParentSpanId);
        Assert.NotEqual(edge.SpanId, downstream.SpanId);
    }

    internal sealed record LogContext(string CorrelationId, string TraceId, string SpanId, string ParentSpanId, string? TraceState);

    internal sealed class CorrelatedLogCapture(string expectedCategory) : ILoggerProvider, ISupportExternalScope
    {
        private readonly string _expectedCategory = expectedCategory;
        private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();
        public ConcurrentQueue<LogContext> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this, categoryName);
        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;
        public void Dispose() { }

        private sealed class CaptureLogger(CorrelatedLogCapture capture, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && category == capture._expectedCategory;

            public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(level) || Activity.Current is not { } activity)
                {
                    return;
                }

                capture._scopes.ForEachScope((scope, current) =>
                {
                    if (scope is IReadOnlyDictionary<string, object> fields &&
                        fields.TryGetValue("correlation.id", out object? value) && value is string id)
                    {
                        capture.Entries.Enqueue(new LogContext(id, current.TraceId.ToString(), current.SpanId.ToString(),
                            current.ParentSpanId.ToString(), current.TraceStateString));
                    }
                }, activity);
            }
        }
    }
}
