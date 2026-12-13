using System.Net;
using Xunit;

namespace Gateway.IntegrationTests;

public sealed class RateLimitTests
{
    private const string Resend = "/identity/resend-confirmation";
    private const string Login = "/identity/login";
    private const string Register = "/identity/register";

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

        using var register = await PostAsync(first.Client, Register);
        using var login = await PostAsync(first.Client, Login);
        using var replica = await PostAsync(second.Client, Resend);
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replica.StatusCode);

        using var rejectedRegistration = await PostAsync(first.Client, Register);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejectedRegistration.StatusCode);
        Assert.False(rejectedRegistration.Headers.Contains("X-Test-Upstream"));
    }

    [Fact]
    public async Task LoginPage_DoesNotConsumeOrRequireThePostQuota()
    {
        await using var gateway = new GatewayFixture(1);
        await gateway.InitializeAsync();

        using var pageBefore = await gateway.Client.GetAsync(Login);
        Assert.Equal(HttpStatusCode.OK, pageBefore.StatusCode);

        using var accepted = await PostAsync(gateway.Client, Login);
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        using var rejected = await PostAsync(gateway.Client, Login);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.False(rejected.Headers.Contains("X-Test-Upstream"));

        using var pageAfter = await gateway.Client.GetAsync(Login);
        Assert.Equal(HttpStatusCode.OK, pageAfter.StatusCode);
        Assert.True(pageAfter.Headers.Contains("X-Test-Upstream"));
    }

    [Fact]
    public async Task FixedWindow_ReplenishesExhaustedQuota()
    {
        await using var gateway = new GatewayFixture(1, window: TimeSpan.FromSeconds(2));
        await gateway.InitializeAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        using var accepted = await PostAsync(gateway.Client, Resend, cancellationToken: timeout.Token);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        using var rejected = await PostAsync(gateway.Client, Resend, cancellationToken: timeout.Token);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);

        // Replenishment runs on a timer, so retry within a deadline instead of sleeping until an assumed boundary.
        using var polls = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        while (true)
        {
            await polls.WaitForNextTickAsync(timeout.Token);
            using var response = await PostAsync(gateway.Client, Resend, cancellationToken: timeout.Token);
            if (response.StatusCode != HttpStatusCode.TooManyRequests)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.True(response.Headers.Contains("X-Test-Upstream"));
                return;
            }
        }
    }

    [Fact]
    public async Task TrustedProxyCanSupplyTheClientIp()
    {
        await using var gateway = new GatewayFixture(1, knownProxy: "127.0.0.1");
        await gateway.InitializeAsync();

        using var firstClient = await PostAsync(gateway.Client, Resend, "192.0.2.30");
        using var secondClient = await PostAsync(gateway.Client, Resend, "192.0.2.31");
        using var rejected = await PostAsync(gateway.Client, Resend, "192.0.2.30");
        Assert.Equal(HttpStatusCode.OK, firstClient.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondClient.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
    }

    [Fact]
    public async Task UntrustedPeerCannotSupplyTheClientIpWhenForwardingIsEnabled()
    {
        await using var gateway = new GatewayFixture(1, knownProxy: "192.0.2.10");
        await gateway.InitializeAsync();

        using var accepted = await PostAsync(gateway.Client, Resend);
        using var rejected = await PostAsync(gateway.Client, Resend, "192.0.2.11");
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.False(rejected.Headers.Contains("X-Test-Upstream"));
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string path, string? forwardedIp = null, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (forwardedIp is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedIp);
        }

        return await client.SendAsync(request, cancellationToken);
    }
}
