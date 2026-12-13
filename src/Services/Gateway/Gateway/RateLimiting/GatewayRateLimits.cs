using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Gateway.RateLimiting;

internal static class GatewayRateLimits
{
    internal static IReadOnlyList<string> Policies { get; } = ["register", "login", "resend-confirmation"];

    internal static void AddGatewayRateLimits(this IServiceCollection services)
    {
        foreach (string policy in Policies)
        {
            string section = $"Gateway:RateLimits:{policy}";
            services.AddOptions<FixedWindowSettings>(policy)
                .BindConfiguration(section)
                .Validate(value => value.PermitLimit > 0 && value.Window > TimeSpan.Zero
                    && value.Window.TotalMilliseconds <= uint.MaxValue - 1,
                    $"{section} requires a positive PermitLimit and a Window supported by the timer.")
                .ValidateOnStart();
        }

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan delay))
                {
                    context.HttpContext.Response.Headers[HeaderNames.RetryAfter] =
                        Math.Max(1, Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };
        });

        services.AddOptions<RateLimiterOptions>().Configure<IOptionsMonitor<FixedWindowSettings>>((options, settings) =>
        {
            foreach (string policy in Policies)
            {
                FixedWindowSettings limits = settings.Get(policy);
                options.AddPolicy(policy, context =>
                {
                    var ip = context.Connection.RemoteIpAddress;
                    string key = (ip is { IsIPv4MappedToIPv6: true } ? ip.MapToIPv4() : ip)?.ToString() ?? "unknown";
                    return RateLimitPartition.GetFixedWindowLimiter((policy, key), _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.PermitLimit,
                        Window = limits.Window,
                        QueueLimit = 0,
                    });
                });
            }
        });
    }

    private sealed class FixedWindowSettings
    {
        public int PermitLimit { get; init; }
        public TimeSpan Window { get; init; }
    }
}
