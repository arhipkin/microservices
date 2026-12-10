using Identity.Api.Middleware;
using Identity.Api.Problems;

namespace Identity.Hosting;

internal static class HttpApiServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityHttpApi(this IServiceCollection services, bool development)
    {
        if (development)
        {
            services.AddOpenApi();
        }

        services.AddControllers().ConfigureApiBehaviorOptions(options =>
        {
            options.SuppressMapClientErrors = true;
            options.InvalidModelStateResponseFactory = _ =>
                ApiProblem.Result(400, "invalid_input", "Некорректное тело запроса.");
        });
        services.AddExceptionHandler<ApiExceptionHandler>();
        services.AddProblemDetails();
        return services;
    }
}
