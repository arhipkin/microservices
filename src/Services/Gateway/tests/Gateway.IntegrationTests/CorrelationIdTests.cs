using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Gateway.IntegrationTests;

public sealed class CorrelationIdTests(GatewayFixture fixture) : IClassFixture<GatewayFixture>
{
    [Fact]
    public async Task Request_WithoutCorrelationId_GeneratesAndForwardsTheSameValue()
    {
        using HttpResponseMessage response = await fixture.Client.GetAsync("/.well-known/openid-configuration");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string effective = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.True(Guid.TryParseExact(effective, "D", out _));
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(effective, body.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Request_WithValidCorrelationId_PreservesIt()
    {
        Guid correlationId = Guid.NewGuid();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/openid-configuration");
        request.Headers.Add("X-Correlation-ID", correlationId.ToString("D"));

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        Assert.Equal(correlationId.ToString("D"), Assert.Single(response.Headers.GetValues("X-Correlation-ID")));
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(correlationId.ToString("D"), body.GetProperty("correlationId").GetString());
    }

    [Theory]
    [InlineData("not-a-uuid")]
    [InlineData("00000000-0000-0000-0000-000000000000-extra")]
    public async Task Request_WithInvalidCorrelationId_ReplacesItBeforeForwarding(string invalid)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/openid-configuration");
        request.Headers.Add("X-Correlation-ID", invalid);

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        string effective = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.NotEqual(invalid, effective);
        Assert.True(Guid.TryParseExact(effective, "D", out _));
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(effective, body.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task UnmatchedRoute_StillReturnsTheEffectiveCorrelationId()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/not-a-route");
        request.Headers.Add("X-Correlation-ID", "invalid");

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        string effective = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.True(Guid.TryParseExact(effective, "D", out _));
    }
}
