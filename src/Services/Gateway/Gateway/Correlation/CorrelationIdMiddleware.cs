namespace Gateway.Correlation;

internal sealed partial class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    internal const string HeaderName = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        var supplied = context.Request.Headers[HeaderName];
        string value = supplied.Count == 1 && supplied[0] is { Length: 36 } id && Guid.TryParseExact(id, "D", out _)
            ? id
            : Guid.NewGuid().ToString("D");

        context.Items[typeof(CorrelationIdMiddleware)] = value;
        // Replace any caller-supplied value so only the validated ID reaches downstream services.
        context.Request.Headers[HeaderName] = value;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = value;
            return Task.CompletedTask;
        });

        using IDisposable? scope = logger.BeginScope(new Dictionary<string, object> { ["correlation.id"] = value });
        LogRequestReceived(logger);
        await next(context);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "HTTP request received")]
    private static partial void LogRequestReceived(ILogger logger);
}
