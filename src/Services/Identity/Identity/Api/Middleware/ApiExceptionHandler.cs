using Identity.Api.Problems;
using Microsoft.AspNetCore.Diagnostics;

namespace Identity.Api.Middleware;

internal sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        int status = exception is BadHttpRequestException badRequest
            ? badRequest.StatusCode
            : StatusCodes.Status500InternalServerError;
        bool clientError = status is >= 400 and < 500;
        if (clientError)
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
            clientError ? "invalid_input" : "internal_error",
            clientError ? "Некорректный запрос." : "Не удалось обработать запрос.",
            cancellationToken);
        return true;
    }
}
