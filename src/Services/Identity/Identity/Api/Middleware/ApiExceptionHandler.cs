using Identity.Api.Problems;
using Identity.Application.Persistence;
using Microsoft.AspNetCore.Diagnostics;

namespace Identity.Api.Middleware;

internal sealed class ApiExceptionHandler(
    IDatabaseAvailability database, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        int status = exception switch
        {
            BadHttpRequestException badRequest => badRequest.StatusCode,
            // A mandatory dependency that cannot be reached must not surface as an opaque failure.
            _ when database.IsUnavailable(exception) => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };
        bool clientError = status is >= 400 and < 500;
        if (status == StatusCodes.Status503ServiceUnavailable)
        {
            logger.LogWarning("A required dependency was unavailable while processing the request.");
        }
        else if (clientError)
        {
            logger.LogWarning("Rejected an invalid API request with status {StatusCode}.", status);
        }
        else
        {
            // Exception messages from request parsing or external adapters may contain sensitive values.
            logger.LogError("Unhandled API exception of type {ErrorType}.", exception.GetType().FullName);
        }

        httpContext.Response.StatusCode = status;
        await ApiProblem.WriteAsync(httpContext,
            status == StatusCodes.Status503ServiceUnavailable ? "dependency_unavailable"
                : clientError ? "invalid_input" : "internal_error",
            status == StatusCodes.Status503ServiceUnavailable ? "Обязательная зависимость временно недоступна."
                : clientError ? "Некорректный запрос." : "Не удалось обработать запрос.",
            cancellationToken);
        return true;
    }
}
