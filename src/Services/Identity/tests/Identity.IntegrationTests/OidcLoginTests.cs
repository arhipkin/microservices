using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class OidcLoginTests
{
    private const string Email = "oidc@example.org";
    private const string Password = "Original1!";
    private const string OtherPassword = "Duplicate2!";
    private const string AuthorizePath = "/connect/authorize";
    private const string TokenPath = "/connect/token";
    private const string UserInfoPath = "/connect/userinfo";
    private const string LoginPath = "/identity/login";
    private const string RejectedMessage = "Не удалось войти. Проверьте email и пароль.";

    [Fact]
    public async Task Discovery_PublishesGatewayIssuerAndEndpoints()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);

        using HttpResponseMessage response = await fixture.Client.GetAsync("/.well-known/openid-configuration", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        JsonElement root = document.RootElement;
        Assert.Equal("https://gateway.example/", root.GetProperty("issuer").GetString());
        Assert.Equal("https://gateway.example/connect/authorize", root.GetProperty("authorization_endpoint").GetString());
        Assert.Equal("https://gateway.example/connect/token", root.GetProperty("token_endpoint").GetString());
        Assert.Equal("https://gateway.example/connect/userinfo", root.GetProperty("userinfo_endpoint").GetString());
        string jwks = root.GetProperty("jwks_uri").GetString() ?? string.Empty;
        Assert.StartsWith("https://gateway.example/", jwks, StringComparison.Ordinal);
        Assert.Contains("jwks", jwks, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("S256", Assert.Single(root.GetProperty("code_challenge_methods_supported").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task Authorize_UnknownClientOrRedirect_RejectsWithoutRedirecting()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        var jar = new CookieJar();

        using HttpResponseMessage unknownClient = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("state", "nonce", Challenge("verifier"), client: "unregistered-client"), ct: ct);
        Assert.NotEqual(HttpStatusCode.Found, unknownClient.StatusCode);
        Assert.Null(unknownClient.Headers.Location);

        using HttpResponseMessage unknownRedirect = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("state", "nonce", Challenge("verifier"), redirect: "https://attacker.example/callback"), ct: ct);
        Assert.NotEqual(HttpStatusCode.Found, unknownRedirect.StatusCode);
        Assert.NotEqual("https://attacker.example/callback", unknownRedirect.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Login_WithoutAntiforgeryToken_DoesNotCreateSession()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();

        string authorize = AuthorizePathOf("state", "nonce", Challenge("verifier"));
        using HttpResponseMessage challengeResponse = await SendAsync(fixture, jar, HttpMethod.Get, authorize, ct: ct);
        Assert.Equal(HttpStatusCode.Found, challengeResponse.StatusCode);
        string loginLocation = LocationPath(challengeResponse);
        using HttpResponseMessage loginPage = await SendAsync(fixture, jar, HttpMethod.Get, loginLocation, ct: ct);
        (_, string returnUrl) = await ReadLoginFormAsync(loginPage, ct);

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = Email,
            ["Password"] = Password,
            ["Flow"] = returnUrl,
        });
        using HttpResponseMessage response = await SendAsync(fixture, jar, HttpMethod.Post, LoginPath, content, ct);
        Assert.NotEqual(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal(0, await CountSessionsAsync(fixture, ct));
    }

    [Fact]
    public async Task Login_AntiforgeryTokenCannotBeUsedWithAnotherAuthorizationFlow()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();
        string verifier = CreateVerifier();

        async Task<(string Token, string Flow)> OpenFormAsync(string state)
        {
            using var challenge = await SendAsync(fixture, jar, HttpMethod.Get,
                AuthorizePathOf(state, "nonce", Challenge(verifier)), ct: ct);
            using var form = await SendAsync(fixture, jar, HttpMethod.Get, LocationPath(challenge), ct: ct);
            return await ReadLoginFormAsync(form, ct);
        }

        (string firstToken, _) = await OpenFormAsync("first");
        (_, string secondFlow) = await OpenFormAsync("second");
        using var response = await SubmitLoginAsync(fixture, jar, firstToken, secondFlow, Password, ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountSessionsAsync(fixture, ct));
    }

    [Fact]
    public async Task Authorize_UnconfiguredClientWithPersistedRegistration_IsRejected()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        await using AsyncServiceScope scope = fixture.CreateScope();
        var clients = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        const string removedClient = "previously-configured";
        await clients.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = removedClient,
            ClientType = OpenIddictConstants.ClientTypes.Public,
            RedirectUris = { new Uri(IdentityFixture.TestRedirectUri) },
            Permissions =
            {
                OpenIddictConstants.Permissions.Endpoints.Authorization,
                OpenIddictConstants.Permissions.Endpoints.Token,
                OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
                OpenIddictConstants.Permissions.ResponseTypes.Code,
            },
        }, ct);

        using var response = await fixture.Client.GetAsync(
            AuthorizePathOf("state", "nonce", Challenge(CreateVerifier()), client: removedClient), ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData(null)]
    public async Task Authorize_RequiresExplicitS256(string? method)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        string path = AuthorizePathOf("state", "nonce", Challenge(CreateVerifier()), challengeMethod: method);

        using var response = await fixture.Client.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Login_AccountLockoutRejectsCorrectPasswordWithSameMessage()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, failedLoginLimit: 2);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();
        using var challenge = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("state", "nonce", Challenge(CreateVerifier())), ct: ct);
        using var form = await SendAsync(fixture, jar, HttpMethod.Get, LocationPath(challenge), ct: ct);
        (string token, string flow) = await ReadLoginFormAsync(form, ct);

        foreach (string password in new[] { OtherPassword, OtherPassword, Password })
        {
            using var response = await SubmitLoginAsync(fixture, jar, token, flow, password, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(RejectedMessage, await response.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        Assert.Equal(0, await CountSessionsAsync(fixture, ct));
    }

    [Fact]
    public async Task Login_BelowFailedAttemptThresholdAllowsCorrectPassword()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, failedLoginLimit: 2);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();
        using var challenge = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("state", "nonce", Challenge(CreateVerifier())), ct: ct);
        using var form = await SendAsync(fixture, jar, HttpMethod.Get, LocationPath(challenge), ct: ct);
        (string token, string flow) = await ReadLoginFormAsync(form, ct);

        using var failed = await SubmitLoginAsync(fixture, jar, token, flow, OtherPassword, ct);
        Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        Assert.Contains(RejectedMessage, await failed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        using var accepted = await SubmitLoginAsync(fixture, jar, token, flow, Password, ct);
        Assert.Equal(HttpStatusCode.Found, accepted.StatusCode);
        Assert.Equal(1, await CountSessionsAsync(fixture, ct));
    }

    [Fact]
    public async Task Login_LockoutIsScopedToTheFailingAccount()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        const string otherEmail = "other@example.org";
        const string otherPassword = "OtherUser3!";
        await using var fixture = await IdentityFixture.CreateAsync(ct, failedLoginLimit: 2);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        IdentityUser other = await CreateAccountAsync(fixture, otherEmail, otherPassword, confirmed: true, ct);
        var jar = new CookieJar();
        using var challenge = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("state", "nonce", Challenge(CreateVerifier())), ct: ct);
        using var form = await SendAsync(fixture, jar, HttpMethod.Get, LocationPath(challenge), ct: ct);
        (string token, string flow) = await ReadLoginFormAsync(form, ct);

        foreach (string password in new[] { OtherPassword, OtherPassword })
        {
            using var failed = await SubmitLoginAsync(fixture, jar, token, flow, Email, password, ct);
            Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
            Assert.Contains(RejectedMessage, await failed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        using var locked = await SubmitLoginAsync(fixture, jar, token, flow, Email, Password, ct);
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        Assert.Contains(RejectedMessage, await locked.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        using var otherLogin = await SubmitLoginAsync(fixture, jar, token, flow, otherEmail, otherPassword, ct);
        Assert.Equal(HttpStatusCode.Found, otherLogin.StatusCode);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        IdentitySession session = await database.IdentitySessions.SingleAsync(ct);
        Assert.Equal(other.Id, session.UserId);
    }

    [Fact]
    public async Task Login_LockoutExpiresAndKeepsAdministrativeBlockState()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        TimeSpan lockoutDuration = TimeSpan.FromMinutes(1);
        await using var fixture = await IdentityFixture.CreateAsync(ct, failedLoginLimit: 2,
            lockoutDuration: lockoutDuration);
        IdentityUser account = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        Guid revocationVersion = await SeedAccountStateAsync(fixture, account.Id, ct);
        var jar = new CookieJar();
        using var challenge = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("state", "nonce", Challenge(CreateVerifier())), ct: ct);
        using var form = await SendAsync(fixture, jar, HttpMethod.Get, LocationPath(challenge), ct: ct);
        (string token, string flow) = await ReadLoginFormAsync(form, ct);

        DateTimeOffset attemptsStartedAt = DateTimeOffset.UtcNow;
        foreach (string password in new[] { OtherPassword, OtherPassword })
        {
            using var failed = await SubmitLoginAsync(fixture, jar, token, flow, password, ct);
            Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
            Assert.Contains(RejectedMessage, await failed.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }
        DateTimeOffset attemptsFinishedAt = DateTimeOffset.UtcNow;

        using var whileLocked = await SubmitLoginAsync(fixture, jar, token, flow, Password, ct);
        Assert.Equal(HttpStatusCode.OK, whileLocked.StatusCode);
        Assert.Contains(RejectedMessage, await whileLocked.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(0, await CountSessionsAsync(fixture, ct));
        await AssertAccountStateAsync(fixture, account.Id, blocked: false, revocationVersion, ct);

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
            IdentityUser locked = await database.Users.SingleAsync(user => user.Id == account.Id, ct);
            DateTimeOffset? lockoutEnd = locked.LockoutEnd;
            Assert.NotNull(lockoutEnd);
            DateTimeOffset lockoutSetAt = lockoutEnd.Value.Subtract(lockoutDuration);
            Assert.InRange(lockoutSetAt, attemptsStartedAt.AddSeconds(-1), attemptsFinishedAt.AddSeconds(1));
            locked.LockoutEnd = DateTimeOffset.UtcNow.AddSeconds(-1);
            await database.SaveChangesAsync(ct);
        }

        using var recovered = await SubmitLoginAsync(fixture, jar, token, flow, Password, ct);
        Assert.Equal(HttpStatusCode.Found, recovered.StatusCode);
        Assert.Equal(1, await CountSessionsAsync(fixture, ct));
        await AssertAccountStateAsync(fixture, account.Id, blocked: false, revocationVersion, ct);
    }

    [Fact]
    public async Task AuthorizationCodeFlow_LimitsAccessTokenLifetimeToSessionExpiry()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, sessionLifetime: TimeSpan.FromMinutes(2));
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();
        string verifier = CreateVerifier();
        string code = await SignInAndGetCodeAsync(fixture, jar, "state", "nonce", verifier, ct);

        TokenResponse tokens = await ExchangeAsync(fixture, code, verifier, ct);

        Assert.InRange(tokens.ExpiresIn, 1, 120);
    }

    [Fact]
    public async Task AuthorizationCodeFlow_RepeatWithoutPasswordReusesActiveSession()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();

        string firstVerifier = CreateVerifier();
        string firstCode = await SignInAndGetCodeAsync(fixture, jar, "state-1", "nonce-1", firstVerifier, ct);
        TokenResponse first = await ExchangeAsync(fixture, firstCode, firstVerifier, ct);
        using HttpResponseMessage firstInfo = await GetUserInfoAsync(fixture, jar, first.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.OK, firstInfo.StatusCode);

        string secondVerifier = CreateVerifier();
        string secondCode = await AuthorizeWithoutPasswordAsync(fixture, jar, "state-2", "nonce-2", secondVerifier, ct);
        TokenResponse second = await ExchangeAsync(fixture, secondCode, secondVerifier, ct);

        Assert.False(string.IsNullOrWhiteSpace(second.AccessToken));
        Assert.Null(second.RefreshToken);
        using HttpResponseMessage secondInfo = await GetUserInfoAsync(fixture, jar, second.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.OK, secondInfo.StatusCode);

        Assert.Equal(1, await CountSessionsAsync(fixture, ct));

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        var session = await database.IdentitySessions.SingleAsync(ct);
        Assert.InRange((session.ExpiresAtUtc - session.CreatedAtUtc).TotalHours, 7.99, 8.01);
    }

    [Fact]
    public async Task UserInfo_ExpiredAccessTokenReturnsUnauthorizedWithoutEndingSession()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        TimeSpan tokenLifetime = TimeSpan.FromSeconds(5);
        await using var fixture = await IdentityFixture.CreateAsync(ct, accessTokenLifetime: tokenLifetime);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();

        string expiredVerifier = CreateVerifier();
        string expiredCode = await SignInAndGetCodeAsync(fixture, jar, "state-1", "nonce-1", expiredVerifier, ct);
        TokenResponse expired = await ExchangeAsync(fixture, expiredCode, expiredVerifier, ct);
        Assert.InRange(expired.ExpiresIn, 1, 5);
        using HttpResponseMessage initiallyAccepted = await GetUserInfoAsync(fixture, jar, expired.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.OK, initiallyAccepted.StatusCode);

        await Task.Delay(tokenLifetime, ct);

        using HttpResponseMessage rejected = await GetUserInfoAsync(fixture, jar, expired.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);

        string activeVerifier = CreateVerifier();
        string activeCode = await AuthorizeWithoutPasswordAsync(fixture, jar, "state-2", "nonce-2", activeVerifier, ct);
        TokenResponse active = await ExchangeAsync(fixture, activeCode, activeVerifier, ct);
        using HttpResponseMessage accepted = await GetUserInfoAsync(fixture, jar, active.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        Assert.Equal(1, await CountSessionsAsync(fixture, ct));
    }

    [Fact]
    public async Task AuthorizationCodeFlow_CapsAccessTokenToSessionAndExpiredSessionRequiresPassword()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        TimeSpan sessionLifetime = TimeSpan.FromSeconds(12);
        await using var fixture = await IdentityFixture.CreateAsync(ct, sessionLifetime: sessionLifetime);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();

        string loginVerifier = CreateVerifier();
        _ = await SignInAndGetCodeAsync(fixture, jar, "state-1", "nonce-1", loginVerifier, ct);
        long loginCompleted = TimeProvider.System.GetTimestamp();

        await Task.Delay(sessionLifetime / 2, ct);

        string cappedVerifier = CreateVerifier();
        string cappedCode = await AuthorizeWithoutPasswordAsync(fixture, jar, "state-2", "nonce-2", cappedVerifier, ct);
        TokenResponse capped = await ExchangeAsync(fixture, cappedCode, cappedVerifier, ct);
        Assert.InRange(capped.ExpiresIn, 1, 6);
        using HttpResponseMessage accepted = await GetUserInfoAsync(fixture, jar, capped.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        // Login completed after the session was created, so its original deadline is at most this late.
        TimeSpan untilOriginalDeadline = sessionLifetime - TimeProvider.System.GetElapsedTime(loginCompleted);
        if (untilOriginalDeadline > TimeSpan.Zero)
        {
            await Task.Delay(untilOriginalDeadline, ct);
        }

        using HttpResponseMessage expired = await GetUserInfoAsync(fixture, jar, capped.AccessToken!, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);

        using HttpResponseMessage challenge = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("state-3", "nonce-3", Challenge(CreateVerifier())), ct: ct);
        Assert.Equal(HttpStatusCode.Found, challenge.StatusCode);
        Assert.StartsWith(LoginPath, LocationPath(challenge), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_UnconfirmedAccount_ShowsNeutralRejectionAndRecordsAudit()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        IdentityUser account = await CreateAccountAsync(fixture, Email, Password, confirmed: false, ct);
        var jar = new CookieJar();

        string authorize = AuthorizePathOf("state", "nonce", Challenge("verifier"));
        using HttpResponseMessage challengeResponse = await SendAsync(fixture, jar, HttpMethod.Get, authorize, ct: ct);
        Assert.Equal(HttpStatusCode.Found, challengeResponse.StatusCode);
        using HttpResponseMessage loginPage = await SendAsync(fixture, jar, HttpMethod.Get,
            LocationPath(challengeResponse), ct: ct);
        (string token, string returnUrl) = await ReadLoginFormAsync(loginPage, ct);

        using HttpResponseMessage response = await SubmitLoginAsync(fixture, jar, token, returnUrl, Password, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(RejectedMessage, await response.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(0, await CountSessionsAsync(fixture, ct));

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        LoginAudit audit = await database.LoginAudits.SingleAsync(ct);
        Assert.Equal("login", audit.Action);
        Assert.Equal("failed", audit.Outcome);
        Assert.Equal(account.Id, audit.TargetId);
        Assert.NotEqual(Guid.Empty, audit.CorrelationId);
    }

    [Fact]
    public async Task AuthorizationCodeFlow_IssuesTokensAndUserInfoReturnsOnlySubject()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        IdentityUser account = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();
        const string state = "expected-state";
        const string nonce = "expected-nonce";
        string verifier = CreateVerifier();

        string code = await SignInAndGetCodeAsync(fixture, jar, state, nonce, verifier, ct);
        TokenResponse tokens = await ExchangeAsync(fixture, code, verifier, ct);

        Assert.False(string.IsNullOrWhiteSpace(tokens.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(tokens.IdToken));
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.InRange(tokens.ExpiresIn, 890, 900);
        Assert.Null(tokens.RefreshToken);

        using JsonDocument idToken = DecodeJwt(tokens.IdToken!);
        Assert.Equal(account.Id, idToken.RootElement.GetProperty("sub").GetString());
        Assert.Equal(nonce, idToken.RootElement.GetProperty("nonce").GetString());

        using HttpResponseMessage userInfo = await SendAsync(fixture, jar, HttpMethod.Get, UserInfoPath, ct: ct,
            configure: request => request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {tokens.AccessToken}"));
        Assert.Equal(HttpStatusCode.OK, userInfo.StatusCode);
        using JsonDocument body = JsonDocument.Parse(await userInfo.Content.ReadAsStringAsync(ct));
        Assert.Single(body.RootElement.EnumerateObject());
        string? subject = body.RootElement.GetProperty("sub").GetString();
        Assert.Equal(account.Id, subject);
        Assert.NotEqual(Email, subject);

        using HttpResponseMessage replay = await TokenRequestAsync(fixture, code, verifier, ct);
        await AssertOAuthErrorAsync(replay, "invalid_grant", ct);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        LoginAudit audit = await database.LoginAudits.SingleAsync(ct);
        Assert.Equal("login", audit.Action);
        Assert.Equal("succeeded", audit.Outcome);
        Assert.Equal(account.Id, audit.TargetId);
    }

    [Fact]
    public async Task AuthorizationCodeFlow_WrongVerifierAndExpiredCodeIssueNoTokens()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct,
            authorizationCodeLifetime: TimeSpan.FromSeconds(1));
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();

        string verifier = CreateVerifier();
        string code = await SignInAndGetCodeAsync(fixture, jar, "state", "nonce", verifier, ct);
        using HttpResponseMessage wrongVerifier = await TokenRequestAsync(fixture, code, "not-the-verifier", ct);
        await AssertOAuthErrorAsync(wrongVerifier, "invalid_grant", ct);

        var secondJar = new CookieJar();
        string expiredCode = await SignInAndGetCodeAsync(fixture, secondJar, "state2", "nonce2", verifier, ct);
        await Task.Delay(TimeSpan.FromMilliseconds(1500), ct);
        using HttpResponseMessage expired = await TokenRequestAsync(fixture, expiredCode, verifier, ct);
        await AssertOAuthErrorAsync(expired, "invalid_grant", ct);
    }

    [Fact]
    public async Task SessionRevocationVersion_InvalidatesTokensAndUnredeemedCodes()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        IdentityUser account = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var jar = new CookieJar();
        string verifier = CreateVerifier();

        string code = await SignInAndGetCodeAsync(fixture, jar, "state", "nonce", verifier, ct);
        TokenResponse tokens = await ExchangeAsync(fixture, code, verifier, ct);
        Assert.NotNull(tokens.AccessToken);

        await BumpRevocationVersionAsync(fixture, account.Id, ct);
        using HttpResponseMessage revoked = await SendAsync(fixture, jar, HttpMethod.Get, UserInfoPath, ct: ct,
            configure: request => request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {tokens.AccessToken}"));
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);

        var secondJar = new CookieJar();
        string pendingVerifier = CreateVerifier();
        string pendingCode = await SignInAndGetCodeAsync(fixture, secondJar, "state2", "nonce2", pendingVerifier, ct);
        await BumpRevocationVersionAsync(fixture, account.Id, ct);
        using HttpResponseMessage pending = await TokenRequestAsync(fixture, pendingCode, pendingVerifier, ct);
        await AssertOAuthErrorAsync(pending, "invalid_grant", ct);
    }

    [Fact]
    public async Task UserInfo_WithoutValidToken_ReturnsUnauthorized()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);

        using HttpResponseMessage anonymous = await fixture.Client.GetAsync(UserInfoPath, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        using HttpResponseMessage invalid = await fixture.Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, UserInfoPath)
        {
            Headers = { Authorization = new("Bearer", "not-a-token") },
        }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
    }

    [Fact]
    public async Task Login_DuplicateRegistrationKeepsOriginalPassword()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);

        using HttpResponseMessage duplicate = await fixture.Client.PostAsJsonAsync("/identity/register",
            new { email = Email, password = OtherPassword }, ct);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var originalJar = new CookieJar();
        string code = await SignInAndGetCodeAsync(fixture, originalJar, "state", "nonce", CreateVerifier(), ct);
        Assert.False(string.IsNullOrWhiteSpace(code));

        var duplicateJar = new CookieJar();
        string authorize = AuthorizePathOf("state", "nonce", Challenge("verifier"));
        using HttpResponseMessage challengeResponse = await SendAsync(fixture, duplicateJar, HttpMethod.Get, authorize, ct: ct);
        using HttpResponseMessage loginPage = await SendAsync(fixture, duplicateJar, HttpMethod.Get,
            LocationPath(challengeResponse), ct: ct);
        (string token, string returnUrl) = await ReadLoginFormAsync(loginPage, ct);
        using HttpResponseMessage rejected = await SubmitLoginAsync(fixture, duplicateJar, token, returnUrl, OtherPassword, ct);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Contains(RejectedMessage, await rejected.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
    }

    private static async Task<string> SignInAndGetCodeAsync(
        IdentityFixture fixture, CookieJar jar, string state, string nonce, string verifier, CancellationToken ct)
    {
        string authorize = AuthorizePathOf(state, nonce, Challenge(verifier));
        using HttpResponseMessage challengeResponse = await SendAsync(fixture, jar, HttpMethod.Get, authorize, ct: ct);
        Assert.Equal(HttpStatusCode.Found, challengeResponse.StatusCode);
        string loginLocation = LocationPath(challengeResponse);
        Assert.False(challengeResponse.Headers.Location!.IsAbsoluteUri);
        Assert.StartsWith(LoginPath, loginLocation, StringComparison.Ordinal);

        using HttpResponseMessage loginPage = await SendAsync(fixture, jar, HttpMethod.Get, loginLocation, ct: ct);
        Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
        Assert.Equal("text/html", loginPage.Content.Headers.ContentType?.MediaType);
        (string token, string returnUrl) = await ReadLoginFormAsync(loginPage, ct);

        using HttpResponseMessage login = await SubmitLoginAsync(fixture, jar, token, returnUrl, Password, ct);
        Assert.Equal(HttpStatusCode.Found, login.StatusCode);
        string authorizeLocation = LocationPath(login);
        Assert.StartsWith(AuthorizePath, authorizeLocation, StringComparison.Ordinal);

        using HttpResponseMessage authorized = await SendAsync(fixture, jar, HttpMethod.Get, authorizeLocation, ct: ct);
        Assert.Equal(HttpStatusCode.Found, authorized.StatusCode);
        Uri callback = authorized.Headers.Location!;
        Assert.StartsWith(IdentityFixture.TestRedirectUri, callback.AbsoluteUri, StringComparison.Ordinal);
        var query = QueryHelpers.ParseQuery(callback.Query);
        Assert.Equal(state, query["state"].ToString());
        string? code = query["code"].ToString();
        Assert.False(string.IsNullOrWhiteSpace(code));
        return code;
    }

    private static async Task<string> AuthorizeWithoutPasswordAsync(
        IdentityFixture fixture, CookieJar jar, string state, string nonce, string verifier, CancellationToken ct)
    {
        using HttpResponseMessage response = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf(state, nonce, Challenge(verifier)), ct: ct);
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Uri callback = response.Headers.Location!;
        Assert.True(callback.IsAbsoluteUri, "An active session should return the browser to the client.");
        Assert.StartsWith(IdentityFixture.TestRedirectUri, callback.AbsoluteUri, StringComparison.Ordinal);
        var query = QueryHelpers.ParseQuery(callback.Query);
        Assert.Equal(state, query["state"].ToString());
        string? code = query["code"].ToString();
        Assert.False(string.IsNullOrWhiteSpace(code));
        return code;
    }

    private static Task<HttpResponseMessage> GetUserInfoAsync(
        IdentityFixture fixture, CookieJar jar, string accessToken, CancellationToken ct)
    {
        return SendAsync(fixture, jar, HttpMethod.Get, UserInfoPath, ct: ct,
            configure: request => request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}"));
    }

    private static async Task<TokenResponse> ExchangeAsync(
        IdentityFixture fixture, string code, string verifier, CancellationToken ct)
    {
        using HttpResponseMessage response = await TokenRequestAsync(fixture, code, verifier, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        JsonElement root = document.RootElement;
        return new TokenResponse(
            root.GetProperty("access_token").GetString(),
            root.GetProperty("token_type").GetString(),
            root.GetProperty("expires_in").GetInt32(),
            root.TryGetProperty("refresh_token", out JsonElement refresh) ? refresh.GetString() : null,
            root.TryGetProperty("id_token", out JsonElement id) ? id.GetString() : null);
    }

    private static Task<HttpResponseMessage> TokenRequestAsync(
        IdentityFixture fixture, string code, string verifier, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = IdentityFixture.TestClientId,
            ["redirect_uri"] = IdentityFixture.TestRedirectUri,
            ["code"] = code,
            ["code_verifier"] = verifier,
        };
        return fixture.Client.PostAsync(TokenPath, new FormUrlEncodedContent(form), ct);
    }

    private static Task<HttpResponseMessage> SubmitLoginAsync(
        IdentityFixture fixture, CookieJar jar, string token, string returnUrl, string password, CancellationToken ct)
    {
        return SubmitLoginAsync(fixture, jar, token, returnUrl, Email, password, ct);
    }

    private static async Task<HttpResponseMessage> SubmitLoginAsync(
        IdentityFixture fixture, CookieJar jar, string token, string returnUrl, string email, string password,
        CancellationToken ct)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = email,
            ["Password"] = password,
            ["Flow"] = returnUrl,
        });
        return await SendAsync(fixture, jar, HttpMethod.Post, LoginPath, content, ct);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        IdentityFixture fixture, CookieJar jar, HttpMethod method, string path, HttpContent? content = null,
        CancellationToken ct = default, Action<HttpRequestMessage>? configure = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        jar.Apply(request);
        configure?.Invoke(request);
        HttpResponseMessage response = await fixture.Client.SendAsync(request, ct);
        jar.Store(response);
        return response;
    }

    private static async Task<(string Token, string ReturnUrl)> ReadLoginFormAsync(
        HttpResponseMessage response, CancellationToken ct)
    {
        string html = await response.Content.ReadAsStringAsync(ct);
        string token = MatchHiddenInput(html, "__RequestVerificationToken");
        string returnUrl = WebUtility.HtmlDecode(MatchHiddenInput(html, "Flow"));
        return (token, returnUrl);
    }

    private static string LocationPath(HttpResponseMessage response)
    {
        Uri location = response.Headers.Location
            ?? throw new InvalidOperationException("The response did not include a Location header.");
        return location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
    }

    private static string MatchHiddenInput(string html, string name)
    {
        Match match = Regex.Match(html,
            $"name=\"{Regex.Escape(name)}\" value=\"([^\"]+)\"",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, $"Hidden input '{name}' was not found in the login form.");
        return match.Groups[1].Value;
    }

    private static async Task<IdentityUser> CreateAccountAsync(
        IdentityFixture fixture, string email, string password, bool confirmed, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var account = new IdentityUser { UserName = email, Email = email, EmailConfirmed = confirmed };
        IdentityResult created = await users.CreateAsync(account, password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Code)));
        ct.ThrowIfCancellationRequested();
        return account;
    }

    private static async Task<Guid> SeedAccountStateAsync(
        IdentityFixture fixture, string userId, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        var state = new AccountState { UserId = userId, RevocationVersion = Guid.NewGuid() };
        database.AccountStates.Add(state);
        await database.SaveChangesAsync(ct);
        return state.RevocationVersion;
    }

    private static async Task AssertAccountStateAsync(
        IdentityFixture fixture, string userId, bool blocked, Guid revocationVersion, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        AccountState state = await database.AccountStates.AsNoTracking()
            .SingleAsync(item => item.UserId == userId, ct);
        Assert.Equal(blocked, state.IsBlocked);
        Assert.Equal(revocationVersion, state.RevocationVersion);
    }

    private static async Task BumpRevocationVersionAsync(
        IdentityFixture fixture, string userId, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        AccountState state = await database.AccountStates.SingleAsync(item => item.UserId == userId, ct);
        state.RevocationVersion = Guid.NewGuid();
        await database.SaveChangesAsync(ct);
    }

    private static async Task<int> CountSessionsAsync(IdentityFixture fixture, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        return await database.IdentitySessions.CountAsync(ct);
    }

    private static async Task AssertOAuthErrorAsync(
        HttpResponseMessage response, string error, CancellationToken ct)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal(error, document.RootElement.GetProperty("error").GetString());
    }

    private static string AuthorizePathOf(string state, string nonce, string challenge,
        string? client = null, string? redirect = null, string? challengeMethod = "S256")
    {
        return QueryHelpers.AddQueryString(AuthorizePath, new Dictionary<string, string?>
        {
            ["client_id"] = client ?? IdentityFixture.TestClientId,
            ["redirect_uri"] = redirect ?? IdentityFixture.TestRedirectUri,
            ["response_type"] = "code",
            ["scope"] = "openid",
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = challengeMethod,
        });
    }

    private static string CreateVerifier()
    {
        return WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    }

    private static string Challenge(string verifier)
    {
        return WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    }

    private static JsonDocument DecodeJwt(string token)
    {
        string[] parts = token.Split('.');
        Assert.Equal(3, parts.Length);
        return JsonDocument.Parse(WebEncoders.Base64UrlDecode(parts[1]));
    }

    private sealed record TokenResponse(
        string? AccessToken, string? TokenType, int ExpiresIn, string? RefreshToken, string? IdToken);

    private sealed class CookieJar
    {
        private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

        public void Store(HttpResponseMessage response)
        {
            if (!response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? headers))
            {
                return;
            }

            foreach (string header in headers)
            {
                string pair = header.Split(';', 2)[0];
                int separator = pair.IndexOf('=', StringComparison.Ordinal);
                if (separator <= 0)
                {
                    continue;
                }

                string name = pair[..separator].Trim();
                string value = pair[(separator + 1)..].Trim();
                if (value.Length == 0)
                {
                    _cookies.Remove(name);
                }
                else
                {
                    _cookies[name] = value;
                }
            }
        }

        public void Apply(HttpRequestMessage request)
        {
            if (_cookies.Count > 0)
            {
                request.Headers.TryAddWithoutValidation("Cookie",
                    string.Join("; ", _cookies.Select(cookie => $"{cookie.Key}={cookie.Value}")));
            }
        }
    }
}
