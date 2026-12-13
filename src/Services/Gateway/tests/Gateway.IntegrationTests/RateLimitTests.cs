using System.Net;
using Xunit;

namespace Gateway.IntegrationTests;

public sealed class RateLimitTests
{
    private const string Resend = "/identity/resend-confirmation";

    [Fact]
    public async Task ExhaustedQuotaRejectsBeforeProxyingAndIsIsolatedByOperationAndReplica()
    {
        await using var first = new GatewayFixture(1);
        await using var second = new GatewayFixture(1);
        await first.InitializeAsync();
        await second.InitializeAsync();

        using var accepted = await PostAsync(first.Client, Resend);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        using var rejected = await PostAsync(first.Client, Resend, "192.0.2.12");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.NotNull(rejected.Headers.RetryAfter?.Delta);
        Assert.False(rejected.Headers.Contains("X-Test-Upstream"));
        Assert.True(rejected.Headers.Contains("X-Correlation-ID"));

        using var register = await PostAsync(first.Client, "/identity/register");
        using var login = await PostAsync(first.Client, "/identity/login");
        using var replica = await PostAsync(second.Client, Resend);
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replica.StatusCode);
    }

    [Fact]
    public async Task TrustedProxyCanSupplyTheClientIp()
    {
        await using var gateway = new GatewayFixture(1, trustLoopback: true);
        await gateway.InitializeAsync();

        using var firstClient = await PostAsync(gateway.Client, Resend, "192.0.2.30");
        using var secondClient = await PostAsync(gateway.Client, Resend, "192.0.2.31");
        using var rejected = await PostAsync(gateway.Client, Resend, "192.0.2.30");
        Assert.Equal(HttpStatusCode.OK, firstClient.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondClient.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string? forwardedIp = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (forwardedIp is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedIp);
        }

        return await client.SendAsync(request);
    }
}
