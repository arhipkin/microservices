using System.Net;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Gateway.IntegrationTests;

public sealed class ProductionTransportTests
{
    [Fact]
    public void ProductionStart_RejectsHttpUpstream()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Program.BuildApp([
            "--environment", "Production",
            "--Identity:Address", "http://identity.example",
        ]));
        Assert.Contains("Identity:Address must be an absolute HTTPS origin", error.Message);
    }

    [Fact]
    public async Task ProductionRequest_RejectsHttpEvenWithForwardedHttpsHeader()
    {
        await using WebApplication app = Program.BuildApp([
            "--environment", "Production",
            "--urls", "http://127.0.0.1:0",
            "--Identity:Address", "https://identity.example",
        ]);
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/openid-configuration");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
