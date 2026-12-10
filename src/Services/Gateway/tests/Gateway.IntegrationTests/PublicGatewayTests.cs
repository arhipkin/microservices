using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Gateway.IntegrationTests;

public sealed class PublicGatewayTests(GatewayFixture fixture) : IClassFixture<GatewayFixture>
{
    [Theory]
    [InlineData("POST", "/identity/register")]
    [InlineData("GET", "/identity/confirm-email?token=sample%2Bvalue")]
    [InlineData("POST", "/identity/resend-confirmation")]
    [InlineData("GET", "/identity/login")]
    [InlineData("GET", "/identity/logout")]
    [InlineData("POST", "/identity/logout")]
    [InlineData("GET", "/.well-known/openid-configuration")]
    [InlineData("GET", "/.well-known/jwks")]
    [InlineData("GET", "/connect/authorize?client_id=sample")]
    [InlineData("POST", "/connect/authorize")]
    [InlineData("POST", "/connect/token")]
    [InlineData("GET", "/connect/userinfo")]
    [InlineData("POST", "/connect/userinfo")]
    public async Task PublicRequest_ReachesIdentityWithOriginalMethodAndPath(string method, string pathAndQuery)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), pathAndQuery);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-token");

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(method, body.GetProperty("method").GetString());
        Assert.Equal(pathAndQuery, body.GetProperty("pathAndQuery").GetString());
    }

    [Fact]
    public async Task LoginPost_PreservesFormRedirectAndSessionCookie()
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["email"] = "test@example.com" });
        using HttpResponseMessage response = await fixture.Client.PostAsync("/identity/login", form);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("email=test%40example.com", Assert.Single(response.Headers.GetValues("X-Test-Form")));
        Assert.Equal("/connect/authorize?state=test", response.Headers.Location?.OriginalString);
        Assert.Equal("identity=test-session; Path=/; HttpOnly", Assert.Single(response.Headers.GetValues("Set-Cookie")));
    }

    [Theory]
    [InlineData("GET", "/identity/register", HttpStatusCode.MethodNotAllowed)]
    [InlineData("POST", "/identity/confirm-email", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "/connect/token", HttpStatusCode.MethodNotAllowed)]
    [InlineData("POST", "/internal/admin/accounts/search", HttpStatusCode.NotFound)]
    [InlineData("POST", "/internal/admin/accounts/test/block", HttpStatusCode.NotFound)]
    [InlineData("POST", "/internal/admin/accounts/test/unblock", HttpStatusCode.NotFound)]
    [InlineData("GET", "/identity/register/extra", HttpStatusCode.NotFound)]
    [InlineData("GET", "/connect/revocation", HttpStatusCode.NotFound)]
    public async Task UnlistedRequest_DoesNotReachIdentity(string method, string path, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-admin-token");
        request.Headers.Add("Origin", "https://app.example");

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
        Assert.False(response.Headers.Contains("X-Test-Upstream"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Discovery_ForwardsGatewayHostAndSchemeInsteadOfClientSuppliedValues()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/openid-configuration");
        request.Headers.Host = "gateway.example";
        request.Headers.Add("X-Forwarded-Host", "other.example");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("gateway.example", body.GetProperty("forwardedHost").GetString());
        Assert.Equal("http", body.GetProperty("forwardedProto").GetString());
    }

    [Fact]
    public async Task UserInfoPreflight_AllowsAuthorizationWithoutCredentialsOrProxying()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/connect/userinfo");
        request.Headers.Add("Origin", "https://app.example");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertPublicCors(response);
        Assert.Equal("GET", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Methods")));
        Assert.Equal("authorization", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Headers")), ignoreCase: true);
        Assert.False(response.Headers.Contains("X-Test-Upstream"));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("test-token", HttpStatusCode.OK)]
    public async Task UserInfoCors_PreservesIdentityStatusAndOverridesUpstreamCors(string? token, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
        request.Headers.Add("Origin", "https://another-app.example");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using HttpResponseMessage response = await fixture.Client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("identity", Assert.Single(response.Headers.GetValues("X-Test-Upstream")));
        AssertPublicCors(response);
        Assert.Equal("X-Correlation-ID", Assert.Single(response.Headers.GetValues("Access-Control-Expose-Headers")));
    }

    private static void AssertPublicCors(HttpResponseMessage response)
    {
        Assert.Equal("*", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }
}
