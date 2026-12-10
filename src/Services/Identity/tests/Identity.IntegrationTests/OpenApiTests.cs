using System.Net;
using System.Text.Json;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class OpenApiTests
{
    [Fact]
    public async Task DevelopmentOpenApiDocument_DescribesRegistrationEndpoint()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);

        using HttpResponseMessage response = await fixture.Client.GetAsync("/openapi/v1.json", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        JsonElement paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/identity/register", out JsonElement registration));
        Assert.True(registration.TryGetProperty("post", out _));
        Assert.True(paths.TryGetProperty("/identity/resend-confirmation", out JsonElement resend));
        Assert.True(resend.TryGetProperty("post", out _));
    }
}
