using System.Net;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class HealthCheckTests
{
    [Theory]
    [InlineData(false, HttpStatusCode.OK)]
    [InlineData(true, HttpStatusCode.ServiceUnavailable)]
    public async Task HealthChecks_DatabaseAvailabilityAffectsReadinessOnly(bool unavailable, HttpStatusCode expectedReadiness)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, unavailable: unavailable);

        using HttpResponseMessage ready = await fixture.Client.GetAsync("/health/ready", ct);
        using HttpResponseMessage live = await fixture.Client.GetAsync("/health/live", ct);

        Assert.Equal(expectedReadiness, ready.StatusCode);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }
}
