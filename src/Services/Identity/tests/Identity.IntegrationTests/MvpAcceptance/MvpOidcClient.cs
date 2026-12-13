using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Identity.IntegrationTests;

internal sealed class MvpOidcClient(HttpClient browser, HttpClient tokenClient, string issuer, JsonWebKeySet keys)
{
    public const string Password = "MvpAcceptance1!";

    public async Task AssertLoginDeniedAsync(string email, CancellationToken ct)
    {
        using var denied = await SubmitCredentialsAsync(AuthorizationPath(IdentityFixture.TestClientId,
            IdentityFixture.TestRedirectUri, "openid", Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"),
            CreateVerifier()), email, ct);
        Assert.Equal(HttpStatusCode.OK, denied.StatusCode);
        Assert.Null(denied.Headers.Location);
        Assert.Contains("Не удалось войти", WebUtility.HtmlDecode(await denied.Content.ReadAsStringAsync(ct)));
    }

    public async Task<(string AccessToken, string Subject)> SignInAsync(string email, CancellationToken ct,
        string? adminSecret = null, bool expectLoginForm = true)
    {
        string clientId = adminSecret is null ? IdentityFixture.TestClientId : MvpAcceptanceFixture.AdminClientId;
        string redirectUri = adminSecret is null ? IdentityFixture.TestRedirectUri : MvpAcceptanceFixture.AdminCallback;
        string scope = adminSecret is null ? "openid" : "openid identity.admin";
        string state = Guid.NewGuid().ToString("N");
        string nonce = Guid.NewGuid().ToString("N");
        string verifier = CreateVerifier();
        string path = AuthorizationPath(clientId, redirectUri, scope, state, nonce, verifier);

        using var start = await browser.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.Found, start.StatusCode);
        Uri callback = start.Headers.Location ?? throw new InvalidOperationException("Missing authorization redirect.");
        Assert.Equal(expectLoginForm, !callback.IsAbsoluteUri);
        if (!callback.IsAbsoluteUri)
        {
            using var login = await SubmitCredentialsAsync(path, email, ct, callback);
            Assert.Equal(HttpStatusCode.Found, login.StatusCode);
            using var authorized = await browser.GetAsync(LocalRedirect(login, "/connect/authorize"), ct);
            Assert.Equal(HttpStatusCode.Found, authorized.StatusCode);
            callback = authorized.Headers.Location ?? throw new InvalidOperationException("Missing client callback.");
        }

        Assert.True(callback.IsAbsoluteUri && callback.GetLeftPart(UriPartial.Path) == redirectUri,
            "Authorization must redirect to the registered client callback.");
        var parameters = QueryHelpers.ParseQuery(callback.Query);
        Assert.Equal(state, parameters["state"].ToString());
        string code = Assert.Single(parameters["code"])!;
        Assert.False(string.IsNullOrWhiteSpace(code));

        using var exchange = new HttpRequestMessage(HttpMethod.Post, "/connect/token");
        var fields = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirectUri,
            ["code"] = code,
            ["code_verifier"] = verifier,
        };
        if (adminSecret is null)
        {
            fields["client_id"] = clientId;
        }
        else
        {
            Assert.Equal("https", tokenClient.BaseAddress!.Scheme);
            exchange.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes($"{clientId}:{adminSecret}")));
        }

        exchange.Content = new FormUrlEncodedContent(fields);
        using var tokens = await tokenClient.SendAsync(exchange, ct);
        Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);
        using var payload = JsonDocument.Parse(await tokens.Content.ReadAsStreamAsync(ct));
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(payload.RootElement.GetProperty("id_token").GetString(),
            new TokenValidationParameters
            {
                ValidIssuer = issuer,
                ValidAudience = clientId,
                IssuerSigningKeys = keys.GetSigningKeys(),
                ValidateIssuerSigningKey = true,
            });
        Assert.True(validation.IsValid, "The ID token must pass validation with the published signing keys.");
        Assert.True(nonce == validation.ClaimsIdentity.FindFirst("nonce")?.Value, "The ID token must carry the original nonce.");
        string? subject = validation.ClaimsIdentity.FindFirst("sub")?.Value;
        string? accessToken = payload.RootElement.GetProperty("access_token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(subject));
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        return (accessToken, subject);
    }

    public async Task LogoutAsync(CancellationToken ct)
    {
        using var form = await browser.GetAsync("/identity/logout", ct);
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        string html = await form.Content.ReadAsStringAsync(ct);
        using var fields = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = HiddenInput(html, "__RequestVerificationToken"),
            ["Session"] = HiddenInput(html, "Session"),
        });
        using var loggedOut = await browser.PostAsync("/identity/logout", fields, ct);
        Assert.Equal(HttpStatusCode.OK, loggedOut.StatusCode);
        Assert.Contains("Вы вышли", WebUtility.HtmlDecode(await loggedOut.Content.ReadAsStringAsync(ct)));
    }

    private async Task<HttpResponseMessage> SubmitCredentialsAsync(string path, string email, CancellationToken ct,
        Uri? loginLocation = null)
    {
        if (loginLocation is null)
        {
            using var start = await browser.GetAsync(path, ct);
            Assert.Equal(HttpStatusCode.Found, start.StatusCode);
            loginLocation = LocalRedirect(start, "/identity/login");
        }

        Assert.False(loginLocation.IsAbsoluteUri);
        Assert.StartsWith("/identity/login?", loginLocation.OriginalString, StringComparison.Ordinal);
        using var form = await browser.GetAsync(loginLocation, ct);
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        string html = await form.Content.ReadAsStringAsync(ct);
        using var fields = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = HiddenInput(html, "__RequestVerificationToken"),
            ["Flow"] = HiddenInput(html, "Flow"),
            ["Email"] = email,
            ["Password"] = Password,
        });
        return await browser.PostAsync("/identity/login", fields, ct);
    }

    private static Uri LocalRedirect(HttpResponseMessage response, string path)
    {
        Uri location = response.Headers.Location ?? throw new InvalidOperationException("Missing local redirect.");
        Assert.True(!location.IsAbsoluteUri && location.OriginalString.StartsWith(path + "?", StringComparison.Ordinal),
            $"Expected a relative redirect to {path}.");
        return location;
    }

    private static string HiddenInput(string html, string name)
    {
        Match match = Regex.Match(html, $"name=\"{Regex.Escape(name)}\" value=\"([^\"]+)\"", RegexOptions.CultureInvariant);
        Assert.True(match.Success, $"Expected the form to contain '{name}'.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static string CreateVerifier() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    private static string AuthorizationPath(string client, string redirectUri, string scope, string state, string nonce,
        string verifier) => QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
    {
        ["client_id"] = client,
        ["redirect_uri"] = redirectUri,
        ["response_type"] = "code",
        ["scope"] = scope,
        ["state"] = state,
        ["nonce"] = nonce,
        ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
        ["code_challenge_method"] = "S256",
    });
}
