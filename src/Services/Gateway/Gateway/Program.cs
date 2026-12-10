using Gateway.Middleware;
using Microsoft.Net.Http.Headers;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace Gateway;

internal static class Program
{
    private const string PublicCors = "PublicIdentity";
    private const string IdentityCluster = "identity";

    private static async Task Main(string[] args)
    {
        await using WebApplication app = BuildApp(WebApplication.CreateBuilder(args));
        await app.RunAsync();
    }

    internal static WebApplication BuildApp(WebApplicationBuilder builder, Action<IReverseProxyBuilder>? configureProxy = null)
    {
        bool requireHttps = !builder.Environment.IsDevelopment();
        builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
        Uri identityAddress = GetIdentityAddress(builder.Configuration, requireHttps);

        builder.Services.AddCors(options => options.AddPolicy(PublicCors, policy => policy
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader()
            .WithExposedHeaders(CorrelationIdMiddleware.HeaderName)));

        IReverseProxyBuilder proxy = builder.Services.AddReverseProxy()
            .LoadFromMemory(
                [
                    PublicRoute("register", "/identity/register", HttpMethods.Post),
                    PublicRoute("confirm-email", "/identity/confirm-email", HttpMethods.Get),
                    PublicRoute("resend-confirmation", "/identity/resend-confirmation", HttpMethods.Post),
                    PublicRoute("login", "/identity/login", HttpMethods.Get, HttpMethods.Post),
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
                }])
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

        WebApplication app = builder.Build();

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

        app.UseRouting();
        app.UseCors();
        app.MapReverseProxy();
        return app;
    }

    private static RouteConfig PublicRoute(string id, string path, params string[] methods)
    {
        return new RouteConfig
        {
            RouteId = id,
            ClusterId = IdentityCluster,
            CorsPolicy = PublicCors,
            Match = new RouteMatch { Path = path, Methods = methods },
        };
    }

    private static Uri GetIdentityAddress(IConfiguration configuration, bool requireHttps)
    {
        if (!Uri.TryCreate(configuration["Identity:Address"], UriKind.Absolute, out Uri? address)
            || (address.Scheme != Uri.UriSchemeHttps && (requireHttps || address.Scheme != Uri.UriSchemeHttp))
            || address.PathAndQuery != "/"
            || address.Fragment.Length != 0
            || address.UserInfo.Length != 0)
        {
            string protocols = requireHttps ? "HTTPS" : "HTTP or HTTPS";
            throw new InvalidOperationException($"Identity:Address must be an absolute {protocols} origin without a path, query, fragment, or credentials.");
        }

        return address;
    }
}
