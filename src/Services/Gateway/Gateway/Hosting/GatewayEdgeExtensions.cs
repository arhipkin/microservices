using System.Net;
using Gateway.Correlation;
using Gateway.Proxy;
using Gateway.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace Gateway.Hosting;

internal static class GatewayEdgeExtensions
{
    public static IServiceCollection AddGatewayEdge(this IServiceCollection services, bool requireHttps,
        Action<IReverseProxyBuilder>? configureProxy = null)
    {
        services.AddIdentityProxy(requireHttps, configureProxy);
        services.AddGatewayRateLimits();
        services.AddOptions<TrustedProxyOptions>()
            .BindConfiguration("Gateway:Forwarding")
            .Validate(options => options.KnownProxies.All(value => IPAddress.TryParse(value, out _)),
                "Gateway:Forwarding:KnownProxies must contain only IP addresses.")
            .ValidateOnStart();
        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<TrustedProxyOptions>>((options, proxies) =>
        {
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (string value in proxies.Value.KnownProxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(value));
            }

            // An empty trust list must disable forwarding, not trust all connections.
            options.ForwardedHeaders = options.KnownProxies.Count > 0
                ? ForwardedHeaders.XForwardedFor : ForwardedHeaders.None;
            options.ForwardLimit = 1;
        });
        return services;
    }

    public static void MapGatewayEdge(this WebApplication app, bool requireHttps)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        if (requireHttps)
        {
            app.Use(async (context, next) =>
            {
                if (!context.Request.IsHttps)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }

                await next(context);
            });
        }

        app.UseForwardedHeaders();
        app.UseRouting();
        app.UseCors();
        app.UseRateLimiter();
        app.MapReverseProxy();
    }

    private sealed class TrustedProxyOptions
    {
        public string[] KnownProxies { get; init; } = [];
    }
}
