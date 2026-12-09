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
            logger.LogWarning(exception, "Rejected an invalid API request.");
        }
        else
        {
            logger.LogError(exception, "Unhandled API exception.");
        }

        httpContext.Response.StatusCode = status;
        await ApiProblem.WriteAsync(httpContext,
            clientError ? "invalid_input" : "internal_error",
            clientError ? "Некорректный запрос." : "Не удалось обработать запрос.",
            cancellationToken);
        return true;
    }
}
