using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Identity.Api.Administration;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class MvpAcceptanceTests
{
    private const string Reader = "mvp-reader@example.org";
    private const string Administrator = "mvp-admin@example.org";
    private const string Search = "/internal/admin/accounts/search";
    private const string CrossOrigin = "https://client.example";

    [Fact]
    public async Task PublicJourney_UsesGatewayForRegistrationOidcAndLogoutWithCorsAndIndependentQuotas()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        CancellationToken ct = deadline.Token;
        await using var fixture = await MvpAcceptanceFixture.StartAsync(ct);
        using var gateway = fixture.CreateClient(fixture.GatewayAddress);
        using var browser = fixture.CreateClient(fixture.GatewayAddress, useCookies: true);
        var (issuer, keys) = await DiscoverAsync(gateway, fixture, ct);
        var oidc = new MvpOidcClient(browser, gateway, issuer, keys);

        await ExpectAsync(RegisterAsync(gateway, Reader, ct), HttpStatusCode.Created);
        await ExpectAsync(RegisterAsync(gateway, Reader, ct), HttpStatusCode.Conflict);
        using var limited = await RegisterAsync(gateway, Reader, ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter?.Delta);
        // A second client IP, supplied by the configured loopback proxy, has its own bucket.
        await ExpectAsync(RegisterAsync(gateway, Reader, ct, "192.0.2.1"), HttpStatusCode.Conflict);
        await ExpectAsync(gateway.PostAsJsonAsync("/identity/resend-confirmation", new { email = "unknown@example.org" }, ct),
            HttpStatusCode.OK);
        await oidc.AssertLoginDeniedAsync(Reader, ct);

        await ConfirmAsync(fixture, gateway, Reader, messageCount: 1, ct);
        var (accessToken, subject) = await oidc.SignInAsync(Reader, ct);
        Assert.NotEqual(Reader, subject);

        using var options = new HttpRequestMessage(HttpMethod.Options, "/connect/userinfo");
        options.Headers.Add("Origin", CrossOrigin);
        options.Headers.Add("Access-Control-Request-Method", "GET");
        options.Headers.Add("Access-Control-Request-Headers", "authorization");
        using var preflight = await gateway.SendAsync(options, ct);
        Assert.Equal(HttpStatusCode.NoContent, preflight.StatusCode);
        AssertCors(preflight);
        Assert.Equal("GET", Assert.Single(preflight.Headers.GetValues("Access-Control-Allow-Methods")));
        Assert.Equal("authorization", Assert.Single(preflight.Headers.GetValues("Access-Control-Allow-Headers")),
            ignoreCase: true);

        using var anonymous = await UserInfoAsync(gateway, null, ct, CrossOrigin);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        AssertCors(anonymous);
        using var allowed = await UserInfoAsync(gateway, accessToken, ct, CrossOrigin);
        AssertCors(allowed);
        await AssertSubjectAsync(allowed, subject, ct);

        await oidc.LogoutAsync(ct);
        await ExpectAsync(UserInfoAsync(gateway, accessToken, ct, CrossOrigin), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task InternalAdminAndAvailability_DistinguishRevocationFromAnUnavailableDatabase()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        CancellationToken ct = deadline.Token;
        await using var fixture = await MvpAcceptanceFixture.StartAsync(ct);
        using var gateway = fixture.CreateClient(fixture.GatewayAddress);
        using var identity = fixture.CreateClient(fixture.IdentityAddress);
        using var adminBrowser = fixture.CreateClient(fixture.GatewayAddress, useCookies: true);
        using var secondAdminBrowser = fixture.CreateClient(fixture.GatewayAddress, useCookies: true);
        using var readerBrowser = fixture.CreateClient(fixture.GatewayAddress, useCookies: true);
        using var otherReaderBrowser = fixture.CreateClient(fixture.GatewayAddress, useCookies: true);
        var (issuer, keys) = await DiscoverAsync(gateway, fixture, ct);
        var admin = new MvpOidcClient(adminBrowser, gateway, issuer, keys);
        var secondAdmin = new MvpOidcClient(secondAdminBrowser, gateway, issuer, keys);
        var reader = new MvpOidcClient(readerBrowser, gateway, issuer, keys);
        var otherReader = new MvpOidcClient(otherReaderBrowser, gateway, issuer, keys);

        await ExpectAsync(RegisterAsync(gateway, Administrator, ct), HttpStatusCode.Created);
        await ConfirmAsync(fixture, gateway, Administrator, messageCount: 1, ct);
        var (adminUserInfo, adminId) = await admin.SignInAsync(Administrator, ct);
        using var output = new StringWriter();
        Assert.Equal(0, await AssignAdministratorCli.RunAsync([AssignAdministratorCli.Name, adminId],
            fixture.Identity.Services, output, ct));
        // Both grants reuse one browser session, but the confidential exchange is server-side over TLS.
        var (adminToken, _) = await admin.SignInAsync(Administrator, ct, fixture.AdminSecret, expectLoginForm: false);

        await ExpectAsync(RegisterAsync(gateway, Reader, ct), HttpStatusCode.Created);
        var pending = await SearchAsync(identity, adminToken, Reader, ct);
        Assert.False(pending.EmailConfirmed);
        await ConfirmAsync(fixture, gateway, Reader, messageCount: 2, ct);
        Assert.Equal(pending with { EmailConfirmed = true }, await SearchAsync(identity, adminToken, Reader, ct));

        var (readerToken, readerId) = await reader.SignInAsync(Reader, ct);
        var (otherReaderToken, otherReaderId) = await otherReader.SignInAsync(Reader, ct);
        Assert.Equal(pending.AccountId, readerId);
        Assert.Equal(readerId, otherReaderId);
        await ExpectAsync(UserInfoAsync(gateway, readerToken, ct), HttpStatusCode.OK);
        await ExpectAsync(UserInfoAsync(gateway, otherReaderToken, ct), HttpStatusCode.OK);

        string block = $"/internal/admin/accounts/{readerId}/block";
        string unblock = $"/internal/admin/accounts/{readerId}/unblock";
        await ExpectAsync(AdminRequestAsync(gateway, adminToken, Search, ct, Reader), HttpStatusCode.NotFound);
        await ExpectAsync(AdminRequestAsync(gateway, adminToken, block, ct), HttpStatusCode.NotFound);
        await ExpectAsync(AdminRequestAsync(gateway, adminToken, unblock, ct), HttpStatusCode.NotFound);
        await ExpectAsync(AdminRequestAsync(identity, adminToken, block, ct), HttpStatusCode.NoContent);
        await ExpectAsync(UserInfoAsync(gateway, readerToken, ct), HttpStatusCode.Unauthorized);
        await reader.AssertLoginDeniedAsync(Reader, ct);
        await ExpectAsync(AdminRequestAsync(identity, adminToken, unblock, ct), HttpStatusCode.NoContent);
        await ExpectAsync(UserInfoAsync(gateway, readerToken, ct), HttpStatusCode.Unauthorized);
        await ExpectAsync(UserInfoAsync(gateway, otherReaderToken, ct), HttpStatusCode.Unauthorized);
        var (activeUserInfo, _) = await reader.SignInAsync(Reader, ct);
        var (activeAdmin, _) = await secondAdmin.SignInAsync(Administrator, ct, fixture.AdminSecret);
        await ExpectAsync(UserInfoAsync(gateway, activeUserInfo, ct), HttpStatusCode.OK);
        Assert.True((await SearchAsync(identity, activeAdmin, Reader, ct)).EmailConfirmed);

        // A successful logout stores a marker for both grants from the same session.
        await admin.LogoutAsync(ct);
        await CheckHealthAsync(identity, HttpStatusCode.OK, ct);
        fixture.DatabaseFault.Unavailable = true;
        await CheckHealthAsync(identity, HttpStatusCode.ServiceUnavailable, ct);
        await ExpectAsync(UserInfoAsync(gateway, adminUserInfo, ct), HttpStatusCode.Unauthorized);
        await ExpectAdminProblemAsync(identity, adminToken, HttpStatusCode.Unauthorized, "invalid_token", ct);
        await AssertUnavailableAsync();

        fixture.RedisFault.Unavailable = true;
        // With neither the cached marker nor the database available, even a previously
        // revoked session cannot be classified reliably by this request.
        await ExpectAsync(UserInfoAsync(gateway, adminUserInfo, ct), HttpStatusCode.ServiceUnavailable);
        await ExpectAdminProblemAsync(identity, adminToken, HttpStatusCode.ServiceUnavailable, "dependency_unavailable", ct);
        await AssertUnavailableAsync();

        fixture.DatabaseFault.Unavailable = false;
        await CheckHealthAsync(identity, HttpStatusCode.OK, ct);
        await ExpectAsync(UserInfoAsync(gateway, adminUserInfo, ct), HttpStatusCode.Unauthorized);
        await ExpectAdminProblemAsync(identity, adminToken, HttpStatusCode.Unauthorized, "invalid_token", ct);
        await ExpectAsync(UserInfoAsync(gateway, activeUserInfo, ct), HttpStatusCode.OK);
        Assert.True((await SearchAsync(identity, activeAdmin, Reader, ct)).EmailConfirmed);

        async Task AssertUnavailableAsync()
        {
            using var unavailable = await UserInfoAsync(gateway, activeUserInfo, ct);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
            string body = await unavailable.Content.ReadAsStringAsync(ct);
            if (!string.IsNullOrEmpty(body))
            {
                using var problem = JsonDocument.Parse(body);
                Assert.False(problem.RootElement.TryGetProperty("sub", out _));
            }
            await ExpectAdminProblemAsync(identity, activeAdmin, HttpStatusCode.ServiceUnavailable, "dependency_unavailable", ct);
        }
    }

    private static async Task<(string Issuer, JsonWebKeySet Keys)> DiscoverAsync(HttpClient gateway,
        MvpAcceptanceFixture fixture, CancellationToken ct)
    {
        string correlationId = Guid.NewGuid().ToString("D");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/openid-configuration");
        request.Headers.Add("X-Correlation-ID", correlationId);
        using var discovery = await gateway.SendAsync(request, ct);
        Assert.Equal(HttpStatusCode.OK, discovery.StatusCode);
        Assert.Equal(correlationId, Assert.Single(discovery.Headers.GetValues("X-Correlation-ID")));
        Assert.Equal(correlationId, Assert.Single(fixture.IdentityLogs.Entries).CorrelationId);
        using var body = JsonDocument.Parse(await discovery.Content.ReadAsStreamAsync(ct));
        string Get(string name) => body.RootElement.GetProperty(name).GetString()!;
        string issuer = Get("issuer");
        Assert.Equal(fixture.GatewayAddress, new Uri(issuer));
        Assert.Equal(new Uri(fixture.GatewayAddress, "/connect/authorize"), new Uri(Get("authorization_endpoint")));
        Assert.Equal(new Uri(fixture.GatewayAddress, "/connect/token"), new Uri(Get("token_endpoint")));
        Assert.Equal(new Uri(fixture.GatewayAddress, "/connect/userinfo"), new Uri(Get("userinfo_endpoint")));
        var jwks = new Uri(Get("jwks_uri"));
        Assert.Equal(new Uri(fixture.GatewayAddress, "/.well-known/jwks"), jwks);
        return (issuer, new JsonWebKeySet(await gateway.GetStringAsync(jwks, ct)));
    }

    private static async Task<HttpResponseMessage> RegisterAsync(HttpClient gateway, string email, CancellationToken ct,
        string? forwardedIp = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/identity/register")
        {
            Content = JsonContent.Create(new { email, password = MvpOidcClient.Password }),
        };
        if (forwardedIp is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedIp);
        }

        return await gateway.SendAsync(request, ct);
    }

    private static async Task ConfirmAsync(MvpAcceptanceFixture fixture, HttpClient gateway, string email,
        int messageCount, CancellationToken ct)
    {
        var mail = Assert.Single(await TestMailbox.WaitForMessagesAsync(fixture.Identity.MailboxDirectory, messageCount, ct),
            mail => mail.RecipientEmail == email);
        var link = new Uri(mail.ConfirmationUrl);
        Assert.Equal(fixture.GatewayAddress.GetLeftPart(UriPartial.Authority), link.GetLeftPart(UriPartial.Authority));
        Assert.Equal("/identity/confirm-email", link.AbsolutePath);
        using var confirmed = await gateway.GetAsync(link, ct);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Contains("Email подтверждён", WebUtility.HtmlDecode(await confirmed.Content.ReadAsStringAsync(ct)));
    }

    private static async Task<HttpResponseMessage> UserInfoAsync(HttpClient gateway, string? token, CancellationToken ct,
        string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await gateway.SendAsync(request, ct);
    }

    private static void AssertCors(HttpResponseMessage response)
    {
        Assert.Equal("*", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    private static async Task AssertSubjectAsync(HttpResponseMessage response, string subject, CancellationToken ct)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        JsonProperty property = Assert.Single(json.RootElement.EnumerateObject());
        Assert.Equal("sub", property.Name);
        Assert.Equal(subject, property.Value.GetString());
    }

    private static async Task<HttpResponseMessage> AdminRequestAsync(HttpClient client, string token, string path,
        CancellationToken ct, string? email = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (email is not null)
        {
            request.Content = JsonContent.Create(new { email });
        }

        return await client.SendAsync(request, ct);
    }

    private static async Task<SearchAccountResponse> SearchAsync(HttpClient identity, string token, string email,
        CancellationToken ct)
    {
        using var response = await AdminRequestAsync(identity, token, Search, ct, email);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.IsType<SearchAccountResponse>(await response.Content.ReadFromJsonAsync<SearchAccountResponse>(ct));
    }

    private static async Task ExpectAdminProblemAsync(HttpClient identity, string token, HttpStatusCode status, string code,
        CancellationToken ct)
    {
        using var response = await AdminRequestAsync(identity, token, Search, ct, Reader);
        await AdminAccountSearchTests.AssertProblemAsync(response, status, code, ct);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        Assert.False(json.RootElement.TryGetProperty("accountId", out _));
        Assert.False(json.RootElement.TryGetProperty("emailConfirmed", out _));
    }

    private static async Task CheckHealthAsync(HttpClient identity, HttpStatusCode readiness, CancellationToken ct)
    {
        await ExpectAsync(identity.GetAsync("/health/ready", ct), readiness);
        await ExpectAsync(identity.GetAsync("/health/live", ct), HttpStatusCode.OK);
    }

    private static async Task ExpectAsync(Task<HttpResponseMessage> request, HttpStatusCode status)
    {
        using var response = await request;
        Assert.Equal(status, response.StatusCode);
    }
}
