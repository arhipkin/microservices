using Gateway.Hosting;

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
        builder.Services.AddGatewayEdge(requireHttps, configureProxy);

        WebApplication app = builder.Build();

        app.MapGatewayEdge(requireHttps);
        return app;
    }
}
