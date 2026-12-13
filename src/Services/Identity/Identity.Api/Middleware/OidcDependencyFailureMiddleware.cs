using Identity.Application.Persistence;

namespace Identity.Api.Middleware;

/// <summary>
/// Keeps the token endpoint on the OAuth error contract when the identity database is unavailable
/// before OpenIddict can produce a protocol error.
/// </summary>
internal sealed class OidcDependencyFailureMiddleware(RequestDelegate next, IDatabaseAvailability database)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (!context.Response.HasStarted
            && context.Request.Path.StartsWithSegments("/connect/token")
            && database.IsUnavailable(exception))
        {
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(
                new
                {
                    error = "temporarily_unavailable",
                    error_description = "The identity database is temporarily unavailable.",
                },
                cancellationToken: context.RequestAborted);
        }
    }
}
