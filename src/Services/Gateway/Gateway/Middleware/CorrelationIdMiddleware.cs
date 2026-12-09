namespace Gateway.Middleware;

internal sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    internal const string HeaderName = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        string? supplied = context.Request.Headers[HeaderName];
        Guid correlationId = supplied is { Length: 36 } && Guid.TryParseExact(supplied, "D", out Guid parsed)
            ? parsed
            : Guid.NewGuid();
        string value = correlationId.ToString("D");

        context.Items[typeof(CorrelationIdMiddleware)] = value;
        // Replace any caller-supplied value so only the validated ID reaches downstream services.
        context.Request.Headers[HeaderName] = value;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = value;
            return Task.CompletedTask;
        });

        using IDisposable? scope = logger.BeginScope(new Dictionary<string, object> { ["correlation.id"] = value });
        await next(context);
    }
}
