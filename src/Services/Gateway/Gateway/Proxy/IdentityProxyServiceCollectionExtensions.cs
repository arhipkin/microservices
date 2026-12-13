using Gateway.Correlation;
using Gateway.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace Gateway.Proxy;

internal static class IdentityProxyServiceCollectionExtensions
{
    private const string PublicCors = "PublicIdentity";
    private const string IdentityCluster = "identity";

    public static IServiceCollection AddIdentityProxy(this IServiceCollection services, bool requireHttps,
        Action<IReverseProxyBuilder>? configureProxy = null)
    {
        string protocols = requireHttps ? "HTTPS" : "HTTP or HTTPS";
        services.AddOptions<IdentityUpstreamOptions>()
            .BindConfiguration(IdentityUpstreamOptions.SectionName)
            .Validate(options => options.HasValidAddress(requireHttps),
                $"Identity:Address must be an absolute {protocols} origin without a path, query, fragment, or credentials.")
            .ValidateOnStart();

        services.AddCors(options => options.AddPolicy(PublicCors, policy => policy
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader()
            .WithExposedHeaders(CorrelationIdMiddleware.HeaderName)));

        services.AddSingleton<IProxyConfigProvider>(sp =>
        {
            var upstream = sp.GetRequiredService<IOptions<IdentityUpstreamOptions>>().Value;
            var identityAddress = new Uri(upstream.Address!);
            return new InMemoryConfigProvider(
                [
                    PublicRoute("register", "/identity/register", HttpMethods.Post),
                    PublicRoute("confirm-email", "/identity/confirm-email", HttpMethods.Get),
                    PublicRoute("resend-confirmation", "/identity/resend-confirmation", HttpMethods.Post),
                    PublicRoute("login-page", "/identity/login", HttpMethods.Get),
                    PublicRoute("login", "/identity/login", HttpMethods.Post),
                    PublicRoute("logout", "/identity/logout", HttpMethods.Get, HttpMethods.Post),
                    PublicRoute("discovery", "/.well-known/openid-configuration", HttpMethods.Get),
                    PublicRoute("jwks", "/.well-known/jwks", HttpMethods.Get),
                    PublicRoute("authorize", "/connect/authorize", HttpMethods.Get, HttpMethods.Post),
                    PublicRoute("token", "/connect/token", HttpMethods.Post),
                    PublicRoute("userinfo", "/connect/userinfo", HttpMethods.Get, HttpMethods.Post),
                ],
                [new ClusterConfig
                {
                    ClusterId = IdentityCluster,
                    Destinations = new Dictionary<string, DestinationConfig>
                    {
                        [IdentityCluster] = new() { Address = identityAddress.AbsoluteUri },
                    },
                }]);
        });

        IReverseProxyBuilder proxy = services.AddReverseProxy()
            .AddTransforms(transforms =>
            {
                // YARP sets X-Forwarded-* from the actual Gateway request.
                transforms.AddRequestHeaderRemove("Forwarded");
                // Browser-facing CORS is owned by Gateway, even if Identity emits its own policy.
                transforms.AddResponseHeaderRemove(HeaderNames.AccessControlAllowOrigin, ResponseCondition.Always);
                transforms.AddResponseHeaderRemove(HeaderNames.AccessControlAllowCredentials, ResponseCondition.Always);
                transforms.AddResponseHeaderRemove(HeaderNames.AccessControlExposeHeaders, ResponseCondition.Always);
            });
        configureProxy?.Invoke(proxy);
        return services;
    }

    private static RouteConfig PublicRoute(string id, string path, params string[] methods)
    {
        return new RouteConfig
        {
            RouteId = id,
            ClusterId = IdentityCluster,
            CorsPolicy = PublicCors,
            RateLimiterPolicy = GatewayRateLimits.Policies.Contains(id) ? id : null,
            Match = new RouteMatch { Path = path, Methods = methods },
        };
    }
}
