using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Identity.IntegrationTests;

public sealed partial class OidcLoginTests
{
    [PostgresFact]
    public async Task OpenIddictCertificateRotation_PreservesCodesAndTokensAcrossReplicas()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        CancellationToken ct = deadline.Token;
        DirectoryInfo secrets = Directory.CreateTempSubdirectory("identity-oidc-certificates-");
        try
        {
            string oldSigning = WriteCertificate(secrets, "old-signing");
            string oldEncryption = WriteCertificate(secrets, "old-encryption");
            string newSigning = WriteCertificate(secrets, "new-signing", lifetimeDays: 7);
            string newEncryption = WriteCertificate(secrets, "new-encryption", lifetimeDays: 7);
            var staged = new Dictionary<string, string?>
            {
                ["DataProtection:ApplicationName"] = "identity-oidc-rotation-test",
                ["DataProtection:CertificatePath"] = WriteCertificate(secrets, "data-protection"),
                ["Oidc:SigningCertificatePath"] = oldSigning,
                ["Oidc:EncryptionCertificatePath"] = oldEncryption,
                ["Oidc:AdditionalSigningCertificates:0:Path"] = newSigning,
                ["Oidc:AdditionalEncryptionCertificates:0:Path"] = newEncryption,
                ["ConfirmationKafka:BootstrapServers"] = "unused:9093",
                ["ConfirmationKafka:Topic"] = "confirmation",
            };
            var switched = new Dictionary<string, string?>(staged)
            {
                ["Oidc:SigningCertificatePath"] = newSigning,
                ["Oidc:EncryptionCertificatePath"] = newEncryption,
                ["Oidc:AdditionalSigningCertificates:0:Path"] = oldSigning,
                ["Oidc:AdditionalEncryptionCertificates:0:Path"] = oldEncryption,
            };
            using var oldSigningCert = LoadRotationCertificate(oldSigning);
            using var newSigningCert = LoadRotationCertificate(newSigning);
            using var oldEncryptionCert = LoadRotationCertificate(oldEncryption);
            using var newEncryptionCert = LoadRotationCertificate(newEncryption);

            await using var issuer = await IdentityFixture.CreateAsync(ct, extraConfiguration: staged, production: true);
            await using AsyncServiceScope scope = issuer.CreateScope();
            string connection = scope.ServiceProvider.GetRequiredService<IdentityDatabase>().Database.GetConnectionString()!;
            await CreateAccountAsync(issuer, Email, Password, confirmed: true, ct);

            await using (var stagedPeer = await IdentityFixture.CreateAsync(ct, extraConfiguration: staged,
                production: true, sharedPostgres: connection))
            {
                _ = await ReadRotationJwksAsync(issuer, oldSigningCert, newSigningCert, ct);
                _ = await ReadRotationJwksAsync(stagedPeer, oldSigningCert, newSigningCert, ct);
            }

            var browser = new CookieJar();
            string firstVerifier = CreateVerifier();
            string firstCode = await SignInAndGetCodeAsync(issuer, browser, "before", "old-nonce", firstVerifier, ct);
            TokenResponse before = await ExchangeAsync(issuer, firstCode, firstVerifier, ct);
            Assert.Equal(oldSigningCert.Thumbprint, new JsonWebToken(before.IdToken!).Kid);
            Assert.Equal(oldEncryptionCert.Thumbprint, new JsonWebToken(before.AccessToken!).Kid);
            string pendingVerifier = CreateVerifier();
            string pendingCode = await AuthorizeWithoutPasswordAsync(issuer, browser, "pending", "new-nonce", pendingVerifier, ct);

            await using var replica = await IdentityFixture.CreateAsync(ct, extraConfiguration: switched,
                production: true, sharedPostgres: connection);
            TokenResponse after = await ExchangeAsync(replica, pendingCode, pendingVerifier, ct);
            Assert.Equal(newSigningCert.Thumbprint, new JsonWebToken(after.IdToken!).Kid);
            Assert.Equal(newEncryptionCert.Thumbprint, new JsonWebToken(after.AccessToken!).Kid);

            JsonWebKeySet keys = await ReadRotationJwksAsync(replica, oldSigningCert, newSigningCert, ct);
            var handler = new JsonWebTokenHandler();
            foreach (string idToken in new[] { before.IdToken!, after.IdToken! })
            {
                TokenValidationResult validation = await handler.ValidateTokenAsync(idToken, new TokenValidationParameters
                {
                    ValidIssuer = issuer.Client.BaseAddress!.AbsoluteUri,
                    ValidAudience = IdentityFixture.TestClientId,
                    IssuerSigningKeys = keys.GetSigningKeys(),
                });
                Assert.True(validation.IsValid, validation.Exception?.Message);
            }

            using var oldTokenOnSwitched = await GetUserInfoAsync(replica, new CookieJar(), before.AccessToken!, ct);
            using var newTokenOnStaged = await GetUserInfoAsync(issuer, new CookieJar(), after.AccessToken!, ct);
            Assert.Equal(HttpStatusCode.OK, oldTokenOnSwitched.StatusCode);
            Assert.Equal(HttpStatusCode.OK, newTokenOnStaged.StatusCode);

            using var form = await SendAsync(replica, browser, HttpMethod.Get, LogoutPath, ct: ct);
            (string token, string session) = await ReadLogoutFormAsync(form, ct);
            using var loggedOut = await SubmitLogoutAsync(replica, browser, token, session, ct);
            Assert.Equal(HttpStatusCode.OK, loggedOut.StatusCode);
            using var revoked = await GetUserInfoAsync(replica, new CookieJar(), before.AccessToken!, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        }
        finally
        {
            secrets.Delete(recursive: true);
        }
    }

    private static X509Certificate2 LoadRotationCertificate(string path) =>
        X509CertificateLoader.LoadPkcs12FromFile(path, null, X509KeyStorageFlags.EphemeralKeySet);

    private static async Task<JsonWebKeySet> ReadRotationJwksAsync(IdentityFixture fixture, X509Certificate2 oldSigning,
        X509Certificate2 newSigning, CancellationToken ct)
    {
        using var discovery = JsonDocument.Parse(await fixture.Client.GetStringAsync("/.well-known/openid-configuration", ct));
        string jwksUri = discovery.RootElement.GetProperty("jwks_uri").GetString()!;
        var keys = new JsonWebKeySet(await fixture.Client.GetStringAsync(jwksUri, ct));
        Assert.Equal(new[] { oldSigning.Thumbprint, newSigning.Thumbprint }.Order(), keys.Keys.Select(key => key.Kid).Order());
        return keys;
    }
}
