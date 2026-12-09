using System.Diagnostics;
using Identity.Application.Registration;

namespace Identity.Api.Middleware;

internal sealed class RequestCorrelationMiddleware(RequestDelegate next, ILogger<RequestCorrelationMiddleware> logger)
{
    private static readonly object _key = new();

    public static RequestCorrelation GetCorrelation(HttpContext context)
    {
        return (RequestCorrelation)context.Items[_key]!; // Set by this middleware before MVC runs.
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var header = context.Request.Headers["X-Correlation-ID"];
        Guid correlationId = header.Count == 1 && header[0] is { Length: 36 } value && Guid.TryParseExact(value, "D", out Guid id)
            ? id
            : Guid.NewGuid();
        Activity? activity = Activity.Current is { IdFormat: ActivityIdFormat.W3C } current ? current : null;
        context.Items[_key] = new RequestCorrelation(correlationId, activity?.Id, activity?.TraceStateString);

        using IDisposable? scope = logger.BeginScope(new Dictionary<string, object> { ["correlation.id"] = correlationId });
        await next(context);
    }
}
