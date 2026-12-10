using Gateway.Middleware;
using Gateway.Proxy;

namespace Gateway;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        await using WebApplication app = BuildApp(WebApplication.CreateBuilder(args));
        await app.RunAsync();
    }

    internal static WebApplication BuildApp(WebApplicationBuilder builder, Action<IReverseProxyBuilder>? configureProxy = null)
    {
        bool requireHttps = !builder.Environment.IsDevelopment();
        builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
        builder.Services.AddIdentityProxy(requireHttps, configureProxy);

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
}
