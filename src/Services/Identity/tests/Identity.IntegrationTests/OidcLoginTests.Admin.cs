using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Identity.Api.Administration;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore.Diagnostics;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Xunit;

namespace Identity.IntegrationTests;

public sealed partial class OidcLoginTests
{
    private const string AdminClientId = "internal-admin-client";
    private const string AdminCallback = "https://admin.example/callback";
    private const string AdminScope = "openid identity.admin";
    private const string SearchPath = "/internal/admin/accounts/search";
    private const string HttpsOrigin = "https://gateway.example";

    [Fact]
    public async Task AdminToken_RequiresHttpsBasicCredentialsAndCorrectPkce()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();
        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, jar, verifier, ct);

        using var noSecret = await AdminTokenRequestAsync(fixture, code, verifier, null, ct);
        await AssertTokenErrorAsync(noSecret, "invalid_client", ct);
        using var wrongSecret = await AdminTokenRequestAsync(fixture, code, verifier, secret + "0", ct);
        await AssertTokenErrorAsync(wrongSecret, "invalid_client", ct);
        using var inBody = await AdminTokenRequestAsync(fixture, code, verifier, secret, ct, useBody: true);
        await AssertTokenErrorAsync(inBody, "invalid_client", ct);
        using var insecure = await AdminTokenRequestAsync(fixture, code, verifier, secret, ct, https: false);
        await AssertTokenErrorAsync(insecure, "invalid_request", ct);
        using var wrongVerifier = await AdminTokenRequestAsync(fixture, code, CreateVerifier(), secret, ct);
        await AssertTokenErrorAsync(wrongVerifier, "invalid_grant", ct);

        Assert.NotNull((await ExchangeAdminAsync(fixture, code, verifier, secret, ct)).AccessToken);
    }

    [Fact]
    public async Task OrdinaryClient_CannotRequestAdminScopeOrUseUserInfoTokenEvenForAdministrator()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await CreateAdminFixtureAsync(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), ct);
        var admin = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        await AssignAdministratorAsync(fixture, admin.Id, ct);
        var jar = new CookieJar();
        string verifier = CreateVerifier();
        string code = await SignInAndGetCodeAsync(fixture, jar, "public-state", "public-nonce", verifier, ct);
        TokenResponse ordinary = await ExchangeAsync(fixture, code, verifier, ct);

        using var denied = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("admin-state", "admin-nonce", Challenge(verifier), scope: AdminScope), ct: ct);
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        Assert.Null(denied.Headers.Location);
        using var userInfo = await GetUserInfoAsync(fixture, jar, ordinary.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.OK, userInfo.StatusCode);
        using var search = await SearchAsync(fixture, ordinary.AccessToken!, Email, ct);
        await AdminAccountSearchTests.AssertProblemAsync(search, HttpStatusCode.Unauthorized, "invalid_token", ct);
    }

    [Fact]
    public async Task AdminSearch_RequiresCurrentRoleAndSession()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct);
        var account = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();
        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, jar, verifier, ct);
        TokenResponse token = await ExchangeAdminAsync(fixture, code, verifier, secret, ct);

        using var forbidden = await SearchAsync(fixture, token.AccessToken!, Email, ct);
        await AdminAccountSearchTests.AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, "insufficient_permissions", ct);
        await AssignAdministratorAsync(fixture, account.Id, ct);
        using var allowed = await SearchAsync(fixture, token.AccessToken!, Email, ct);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        using var form = await SendAsync(fixture, jar, HttpMethod.Get, HttpsOrigin + LogoutPath, ct: ct);
        (string antiforgery, string session) = await ReadLogoutFormAsync(form, ct);
        using var payload = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgery,
            ["Session"] = session,
        });
        using var logout = await SendAsync(fixture, jar, HttpMethod.Post, HttpsOrigin + LogoutPath, payload, ct);
        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        using var revoked = await SearchAsync(fixture, token.AccessToken!, Email, ct);
        await AdminAccountSearchTests.AssertProblemAsync(revoked, HttpStatusCode.Unauthorized, "invalid_token", ct);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Forbidden, "insufficient_permissions")]
    [InlineData(false, HttpStatusCode.Unauthorized, "invalid_token")]
    public async Task AdminSearch_RequiresBothScopeAndAudience(bool omitScope, HttpStatusCode status, string problem)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct, configureOidc: options =>
            options.Handlers.Add(OpenIddictServerHandlerDescriptor.CreateBuilder<OpenIddictServerEvents.ProcessSignInContext>()
                .SetOrder(OpenIddictServerHandlers.PrepareAccessTokenPrincipal.Descriptor.Order + 2)
                .UseInlineHandler(context =>
                {
                    if (context.AccessTokenPrincipal is { } token)
                    {
                        if (omitScope)
                        {
                            token.SetScopes("openid");
                        }
                        else
                        {
                            token.SetAudiences("another-api");
                        }
                    }

                    return ValueTask.CompletedTask;
                }).Build()));
        var admin = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        await AssignAdministratorAsync(fixture, admin.Id, ct);
        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, new CookieJar(), verifier, ct);
        TokenResponse token = await ExchangeAdminAsync(fixture, code, verifier, secret, ct);

        using var denied = await SearchAsync(fixture, token.AccessToken!, Email, ct);
        await AdminAccountSearchTests.AssertProblemAsync(denied, status, problem, ct);
    }

    [Theory]
    [InlineData(4, 10, 240)]
    [InlineData(10, 4, 240)]
    public async Task AdminToken_UsesIndependentLifetimeCappedByTheSession(int adminMinutes, int sessionMinutes,
        int expectedMaxSeconds)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct, TimeSpan.FromMinutes(adminMinutes),
            TimeSpan.FromMinutes(sessionMinutes), userInfoLifetime: TimeSpan.FromMinutes(2));
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, new CookieJar(), verifier, ct);
        TokenResponse token = await ExchangeAdminAsync(fixture, code, verifier, secret, ct);
        Assert.InRange(token.ExpiresIn, expectedMaxSeconds - 10, expectedMaxSeconds);
    }

    [Fact]
    public async Task AdminSearch_RejectsExpiredTokenBeforeSessionEnds()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct, configureOidc: options =>
            options.Handlers.Add(OpenIddictServerHandlerDescriptor.CreateBuilder<OpenIddictServerEvents.ProcessSignInContext>()
                .SetOrder(OpenIddictServerHandlers.PrepareAccessTokenPrincipal.Descriptor.Order + 2)
                .UseInlineHandler(context =>
                {
                    if (context.AccessTokenPrincipal is { } token)
                    {
                        DateTimeOffset now = DateTimeOffset.UtcNow;
                        token.SetCreationDate(now.AddMinutes(-15));
                        token.SetExpirationDate(now.AddSeconds(-1));
                    }

                    return ValueTask.CompletedTask;
                }).Build()));
        var admin = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        await AssignAdministratorAsync(fixture, admin.Id, ct);
        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, new CookieJar(), verifier, ct);
        using var issued = await AdminTokenRequestAsync(fixture, code, verifier, secret, ct);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        using JsonDocument json = JsonDocument.Parse(await issued.Content.ReadAsStringAsync(ct));
        string accessToken = json.RootElement.GetProperty("access_token").GetString()!;

        using var denied = await SearchAsync(fixture, accessToken, Email, ct);
        await AdminAccountSearchTests.AssertProblemAsync(denied, HttpStatusCode.Unauthorized, "invalid_token", ct);
    }

    [Fact]
    public async Task AdminSearch_DatabaseUnavailableReturnsProblemWithoutData()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var databaseFailure = new FailDatabaseReads();
        await using var fixture = await CreateAdminFixtureAsync(secret, ct, databaseFailure: databaseFailure);
        var admin = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        await AssignAdministratorAsync(fixture, admin.Id, ct);
        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, new CookieJar(), verifier, ct);
        TokenResponse token = await ExchangeAdminAsync(fixture, code, verifier, secret, ct);

        databaseFailure.Armed = true;
        using var unavailable = await SearchAsync(fixture, token.AccessToken!, Email, ct);
        await AdminAccountSearchTests.AssertProblemAsync(unavailable, HttpStatusCode.ServiceUnavailable,
            "dependency_unavailable", ct);
    }

    [Fact]
    public async Task AdminToken_SearchReportsConfirmationWithoutChangingAccount()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct);
        var admin = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        await AssignAdministratorAsync(fixture, admin.Id, ct);
        const string targetEmail = "target@example.org";
        using var registration = await fixture.Client.PostAsJsonAsync("/identity/register",
            new { email = targetEmail, password = OtherPassword }, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, new CookieJar(), verifier, ct);
        TokenResponse token = await ExchangeAdminAsync(fixture, code, verifier, secret, ct);
        Assert.InRange(token.ExpiresIn, 890, 900);
        using var userInfo = await GetUserInfoAsync(fixture, new CookieJar(), token.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, userInfo.StatusCode);

        using var before = await SearchAsync(fixture, token.AccessToken!, targetEmail.ToUpperInvariant(), ct);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        var pending = Assert.IsType<SearchAccountResponse>(await before.Content.ReadFromJsonAsync<SearchAccountResponse>(ct));
        Assert.False(pending.EmailConfirmed);
        Assert.False(string.IsNullOrEmpty(pending.AccountId));
        using var repeated = await SearchAsync(fixture, token.AccessToken!, targetEmail, ct);
        Assert.Equal(pending, await repeated.Content.ReadFromJsonAsync<SearchAccountResponse>(ct));

        var mail = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);
        using var confirmation = await fixture.Client.GetAsync(new Uri(mail.ConfirmationUrl).PathAndQuery, ct);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        using var after = await SearchAsync(fixture, token.AccessToken!, targetEmail, ct);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        Assert.Equal(pending with { EmailConfirmed = true }, await after.Content.ReadFromJsonAsync<SearchAccountResponse>(ct));

        using var missing = await SearchAsync(fixture, token.AccessToken!, "missing@example.org", ct);
        await AdminAccountSearchTests.AssertProblemAsync(missing, HttpStatusCode.NotFound, "account_not_found", ct);
        using var badEmail = await SearchAsync(fixture, token.AccessToken!, "bad-email", ct);
        await AdminAccountSearchTests.AssertProblemAsync(badEmail, HttpStatusCode.BadRequest, "invalid_input", ct);
    }

    private static Task<IdentityFixture> CreateAdminFixtureAsync(string secret, CancellationToken ct,
        TimeSpan? adminLifetime = null, TimeSpan? sessionLifetime = null, TimeSpan? userInfoLifetime = null,
        Action<OpenIddictServerOptions>? configureOidc = null, IInterceptor? databaseFailure = null,
        IPasswordHasher<IdentityUser>? passwordHasher = null)
    {
        var configuration = new Dictionary<string, string?>
        {
            ["Oidc:AdminClient:ClientId"] = AdminClientId,
            ["Oidc:AdminClient:ClientSecret"] = secret,
            ["Oidc:AdminClient:RedirectUris:0"] = AdminCallback,
        };
        if (adminLifetime is { } lifetime)
        {
            configuration["Oidc:AdminAccessTokenLifetime"] = lifetime.ToString();
        }

        return IdentityFixture.CreateAsync(ct, sessionLifetime: sessionLifetime, accessTokenLifetime: userInfoLifetime,
            extraConfiguration: configuration, configureOidc: configureOidc, interceptor: databaseFailure,
            passwordHasher: passwordHasher);
    }

    private static async Task AssertTokenErrorAsync(HttpResponseMessage response, string error, CancellationToken ct)
    {
        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized);
        using JsonDocument json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal(error, json.RootElement.GetProperty("error").GetString());
        Assert.False(json.RootElement.TryGetProperty("access_token", out _));
    }

    private static async Task AssignAdministratorAsync(IdentityFixture fixture, string accountId, CancellationToken ct)
    {
        using var output = new StringWriter();
        Assert.Equal(0, await AssignAdministratorCli.RunAsync([AssignAdministratorCli.Name, accountId],
            fixture.Services, output, ct));
    }

    private static async Task<string> AuthorizeAdminAsync(IdentityFixture fixture, CookieJar jar, string verifier,
        CancellationToken ct, string email = Email)
    {
        const string state = "admin-state";
        using var start = await SendAsync(fixture, jar, HttpMethod.Get,
            HttpsOrigin + AuthorizePathOf(state, "admin-nonce", Challenge(verifier), AdminClientId, AdminCallback,
                scope: AdminScope), ct: ct);
        Assert.Equal(HttpStatusCode.Found, start.StatusCode);
        using var form = await SendAsync(fixture, jar, HttpMethod.Get, HttpsOrigin + LocationPath(start), ct: ct);
        (string token, string flow) = await ReadLoginFormAsync(form, ct);
        using var data = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = email,
            ["Password"] = Password,
            ["Flow"] = flow,
        });
        using var login = await SendAsync(fixture, jar, HttpMethod.Post, HttpsOrigin + LoginPath, data, ct);
        Assert.Equal(HttpStatusCode.Found, login.StatusCode);
        using var authorized = await SendAsync(fixture, jar, HttpMethod.Get, HttpsOrigin + LocationPath(login), ct: ct);
        Assert.Equal(HttpStatusCode.Found, authorized.StatusCode);
        Uri callback = authorized.Headers.Location!;
        Assert.StartsWith(AdminCallback, callback.AbsoluteUri, StringComparison.Ordinal);
        var parameters = QueryHelpers.ParseQuery(callback.Query);
        Assert.Equal(state, parameters["state"].ToString());
        return Assert.Single(parameters["code"])!;
    }

    private static async Task<TokenResponse> ExchangeAdminAsync(IdentityFixture fixture, string code, string verifier,
        string secret, CancellationToken ct)
    {
        using var response = await AdminTokenRequestAsync(fixture, code, verifier, secret, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        JsonElement root = json.RootElement;
        return new TokenResponse(root.GetProperty("access_token").GetString(), root.GetProperty("token_type").GetString(),
            root.GetProperty("expires_in").GetInt32(), null, null);
    }

    private static async Task<HttpResponseMessage> AdminTokenRequestAsync(IdentityFixture fixture, string code,
        string verifier, string? secret, CancellationToken ct, bool https = true, bool useBody = false)
    {
        var fields = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = AdminCallback,
            ["code_verifier"] = verifier,
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, https ? HttpsOrigin + TokenPath : TokenPath);
        if (secret is null || useBody)
        {
            fields["client_id"] = AdminClientId;
            if (secret is not null)
            {
                fields["client_secret"] = secret;
            }
        }
        else
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes($"{AdminClientId}:{secret}")));
        }

        request.Content = new FormUrlEncodedContent(fields);
        return await fixture.Client.SendAsync(request, ct);
    }

    private static async Task<HttpResponseMessage> SearchAsync(IdentityFixture fixture, string accessToken, string email,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, HttpsOrigin + SearchPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = JsonContent.Create(new { email });
        return await fixture.Client.SendAsync(request, ct);
    }
}
