using System.Net;
using System.Text.Json;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class OpenApiTests
{
    [Fact]
    public async Task DevelopmentOpenApiAndScalar_ExposeRegistrationAndBearerUserInfo()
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
        JsonElement scheme = document.RootElement.GetProperty("components").GetProperty("securitySchemes")
            .GetProperty("Bearer");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
        Assert.Equal("JWT", scheme.GetProperty("bearerFormat").GetString());
        Assert.True(paths.TryGetProperty("/connect/userinfo", out JsonElement userInfo), paths.GetRawText());
        foreach (string method in new[] { "get", "post" })
        {
            Assert.True(userInfo.TryGetProperty(method, out JsonElement operation), userInfo.GetRawText());
            Assert.True(operation.TryGetProperty("security", out JsonElement security), operation.GetRawText());
            Assert.True(security[0].TryGetProperty("Bearer", out _));
        }
        Assert.False(registration.GetProperty("post").TryGetProperty("security", out _));

        foreach (string action in new[] { "block", "unblock" })
        {
            JsonElement operation = paths.GetProperty($"/internal/admin/accounts/{{accountId}}/{action}").GetProperty("post");
            Assert.True(operation.GetProperty("security")[0].TryGetProperty("Bearer", out _));
            Assert.True(operation.GetProperty("responses").TryGetProperty("204", out _));
        }

        using HttpResponseMessage scalar = await fixture.Client.GetAsync("/scalar/v1", ct);
        Assert.Equal(HttpStatusCode.OK, scalar.StatusCode);
        Assert.Equal("text/html", scalar.Content.Headers.ContentType?.MediaType);
    }
}
