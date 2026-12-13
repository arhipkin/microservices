using System.Diagnostics;
using Identity.Application.Registration;

namespace Identity.Api.Middleware;

internal sealed partial class RequestCorrelationMiddleware(RequestDelegate next, ILogger<RequestCorrelationMiddleware> logger)
{
    private static readonly object _key = new();

    public static RequestCorrelation GetCorrelation(HttpContext context)
    {
        return (RequestCorrelation)context.Items[_key]!; // Set by this middleware before MVC runs.
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var header = context.Request.Headers["X-Correlation-ID"];
        string? supplied = header.Count == 1 ? header[0] : null;
        Guid correlationId;
        if (supplied is not { Length: 36 } || !Guid.TryParseExact(supplied, "D", out correlationId))
        {
            correlationId = Guid.NewGuid();
            supplied = correlationId.ToString("D");
        }
        Activity? activity = Activity.Current is { IdFormat: ActivityIdFormat.W3C } current ? current : null;
        context.Items[_key] = new RequestCorrelation(correlationId, activity?.Id, activity?.TraceStateString);

        using IDisposable? scope = logger.BeginScope(new Dictionary<string, object> { ["correlation.id"] = supplied });
        LogRequestReceived(logger);
        await next(context);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "HTTP request received")]
    private static partial void LogRequestReceived(ILogger logger);
}
