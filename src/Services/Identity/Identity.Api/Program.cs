using Identity.Api.Administration;
using Identity.Api.Middleware;
using Identity.Api.Problems;
using Identity.Application.Registration;
using Identity.Hosting;
using Identity.Infrastructure.Hosting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;

namespace Identity;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is [PostgresMigrationCli.Name, ..])
        {
            return await PostgresMigrationCli.RunAsync(args);
        }

        bool assignAdministrator = args is [AssignAdministratorCli.Name, ..];
        await using WebApplication app = BuildApp(WebApplication.CreateBuilder(assignAdministrator ? [] : args));
        if (assignAdministrator)
        {
            return await AssignAdministratorCli.RunAsync(args, app.Services, Console.Out, CancellationToken.None);
        }

        await app.RunAsync();
        return 0;
    }

    internal static WebApplication BuildApp(WebApplicationBuilder builder)
    {
        bool development = builder.Environment.IsDevelopment();

        builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("Identity"))
            .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation());
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddMediator(options =>
        {
            options.Assemblies = [typeof(RegisterAccountCommand)];
            options.ServiceLifetime = ServiceLifetime.Scoped;
        });
        builder.Services
            .AddIdentityPersistence(development)
            .AddIdentityAuthentication(builder.Configuration, development)
            .AddAccountServices(development)
            .AddIdentityHttpApi(development);

        WebApplication app = builder.Build();
        app.UseMiddleware<RequestCorrelationMiddleware>();
        app.UseExceptionHandler();
        app.UseMiddleware<OidcDependencyFailureMiddleware>();
        app.UseStatusCodePages(async context =>
        {
            HttpContext http = context.HttpContext;
            if (http.Request.Path.StartsWithSegments("/identity") ||
                http.Request.Path.StartsWithSegments("/internal/admin/accounts/search"))
            {
                bool clientError = http.Response.StatusCode is >= 400 and < 500;
                await ApiProblem.WriteAsync(http,
                    clientError ? "invalid_input" : "internal_error",
                    clientError ? "Некорректный запрос." : "Не удалось обработать запрос.",
                    http.RequestAborted);
            }
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        if (development)
        {
            app.MapOpenApi();
            app.MapScalarApiReference();
        }

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(PersistenceServiceCollectionExtensions.ReadyTag),
        });
        return app;
    }
}
