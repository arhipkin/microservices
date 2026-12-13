using Identity.Api.Administration;
using Identity.Api.Authentication;
using Identity.Api.Logout;
using Identity.Api.Middleware;
using Identity.Api.Problems;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.OpenApi;

namespace Identity.Hosting;

internal static class HttpApiServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityHttpApi(this IServiceCollection services, bool development)
    {
        if (development)
        {
            services.AddOpenApi(options =>
            {
                options.AddDocumentTransformer((document, _, _) =>
                {
                    document.Components ??= new OpenApiComponents();
                    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                    document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        BearerFormat = "JWT",
                    };
                    return Task.CompletedTask;
                });
                options.AddOperationTransformer((operation, context, _) =>
                {
                    if (context.Description.ActionDescriptor is ControllerActionDescriptor action &&
                        (action.ControllerTypeInfo.AsType() == typeof(UserInfoController) ||
                         action.ControllerTypeInfo.AsType() == typeof(AdminAccountsController)))
                    {
                        operation.Security ??= [];
                        operation.Security.Add(new OpenApiSecurityRequirement
                        {
                            [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = [],
                        });
                    }

                    return Task.CompletedTask;
                });
            });
        }

        services.AddSingleton<LoginFlow>();
        services.AddSingleton<LogoutSessionToken>();
        services.AddSingleton<IAntiforgeryAdditionalDataProvider>(sp => sp.GetRequiredService<LoginFlow>());
        services.AddAntiforgery(options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });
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
