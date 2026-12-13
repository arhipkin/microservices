using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class AdminAccountSearchTests
{
    private const string SearchPath = "/internal/admin/accounts/search";

    [Fact]
    public async Task Search_WithoutBearerToken_ReturnsUnauthorizedProblem()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);

        using HttpResponseMessage response = await fixture.Client.PostAsJsonAsync(SearchPath,
            new { email = "user@example.org" }, ct);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "invalid_token", ct);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
    }

    [Fact]
    public async Task OpenApi_DescribesSearchWithBearerAuthentication()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using var response = await fixture.Client.GetAsync("/openapi/v1.json", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument openApi = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        JsonElement root = openApi.RootElement;
        JsonElement operation = root.GetProperty("paths").GetProperty(SearchPath).GetProperty("post");
        Assert.Contains(operation.GetProperty("security").EnumerateArray(), entry => entry.TryGetProperty("Bearer", out _));
        Assert.Equal("JWT", root.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer")
            .GetProperty("bearerFormat").GetString());
    }

    internal static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code,
        CancellationToken ct)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal((int)status, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }
}
