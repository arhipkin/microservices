using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Identity.IntegrationTests;

public sealed partial class OidcLoginTests
{
    [PostgresFact]
    public async Task DataProtectionRotation_PreservesOldCookieAndConfirmationLinkAcrossReplicas()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        CancellationToken ct = deadline.Token;
        DirectoryInfo secrets = Directory.CreateTempSubdirectory("identity-certificates-");
        try
        {
            string oldCertificate = WriteCertificate(secrets, "old-key-ring");
            string newCertificate = WriteCertificate(secrets, "new-key-ring");
            var settings = new Dictionary<string, string?>
            {
                ["DataProtection:ApplicationName"] = "identity-rotation-test",
                ["DataProtection:CertificatePath"] = oldCertificate,
                ["Oidc:SigningCertificatePath"] = WriteCertificate(secrets, "oidc-signing"),
                ["Oidc:EncryptionCertificatePath"] = WriteCertificate(secrets, "oidc-encryption"),
                ["ConfirmationKafka:BootstrapServers"] = "unused:9093",
                ["ConfirmationKafka:Topic"] = "confirmation",
            };
            await using var issuer = await IdentityFixture.CreateAsync(ct, extraConfiguration: settings, production: true);
            var oldKey = CreateActiveKey(issuer, DateTimeOffset.UtcNow.AddDays(-1));
            await CreateAccountAsync(issuer, Email, Password, confirmed: true, ct);
            var browser = new CookieJar();
            _ = await SignInAndGetCodeAsync(issuer, browser, "before", "nonce", CreateVerifier(), ct);
            string originalCookies = browser.HeaderValue;
            string oldLink = await RegisterAndReadLinkAsync(issuer, "pending-before@example.org", ct);

            await using AsyncServiceScope issuerScope = issuer.CreateScope();
            var database = issuerScope.ServiceProvider.GetRequiredService<IdentityDatabase>();
            string connection = database.Database.GetConnectionString()!;
            string originalXml = await ReadEncryptedKeyAsync(database, oldKey.KeyId, ct);

            settings["DataProtection:CertificatePath"] = newCertificate;
            settings["DataProtection:DecryptionCertificates:0:Path"] = oldCertificate;
            string newLink;
            IKey newKey;
            await using (var replica = await IdentityFixture.CreateAsync(ct, extraConfiguration: settings,
                production: true, sharedPostgres: connection))
            {
                // Force the normal key-write path instead of waiting for automatic key renewal.
                newKey = CreateActiveKey(replica, DateTimeOffset.UtcNow);
                _ = await AuthorizeWithoutPasswordAsync(replica, browser, "rotated", "nonce", CreateVerifier(), ct);
                newLink = await RegisterAndReadLinkAsync(replica, "pending-after@example.org", ct);
            }

            await using var restarted = await IdentityFixture.CreateAsync(ct, extraConfiguration: settings,
                production: true, sharedPostgres: connection);
            _ = await AuthorizeWithoutPasswordAsync(restarted, browser, "restarted", "nonce", CreateVerifier(), ct);
            using var confirmedOld = await restarted.Client.GetAsync(oldLink, ct);
            Assert.Equal(HttpStatusCode.OK, confirmedOld.StatusCode);

            Assert.Equal(originalXml, await ReadEncryptedKeyAsync(database, oldKey.KeyId, ct));
            _ = await ReadEncryptedKeyAsync(database, newKey.KeyId, ct);

            // Even with access to the same keys, a different application name cannot use these payloads.
            var isolatedSettings = new Dictionary<string, string?>(settings)
            {
                ["DataProtection:ApplicationName"] = "other-deployment",
            };
            await using (var isolated = await IdentityFixture.CreateAsync(ct, extraConfiguration: isolatedSettings,
                production: true, sharedPostgres: connection))
            {
                using var foreignCookie = await AuthorizeWithCookieAsync(isolated, originalCookies, ct);
                Assert.StartsWith(LoginPath, LocationPath(foreignCookie), StringComparison.Ordinal);
                using var foreignLink = await isolated.Client.GetAsync(oldLink, ct);
                Assert.Equal(HttpStatusCode.BadRequest, foreignLink.StatusCode);
            }

            using var logoutForm = await SendAsync(restarted, browser, HttpMethod.Get, LogoutPath, ct: ct);
            (string token, string session) = await ReadLogoutFormAsync(logoutForm, ct);
            using var loggedOut = await SubmitLogoutAsync(restarted, browser, token, session, ct);
            Assert.Equal(HttpStatusCode.OK, loggedOut.StatusCode);
            using var revoked = await AuthorizeWithCookieAsync(restarted, originalCookies, ct);
            Assert.StartsWith(LoginPath, LocationPath(revoked), StringComparison.Ordinal);

            // A reader holding only the new certificate can read the newly issued link.
            settings.Remove("DataProtection:DecryptionCertificates:0:Path");
            await using var newOnly = await IdentityFixture.CreateAsync(ct, extraConfiguration: settings,
                production: true, sharedPostgres: connection);
            using var confirmedNew = await newOnly.Client.GetAsync(newLink, ct);
            Assert.Equal(HttpStatusCode.OK, confirmedNew.StatusCode);
            using var unreadableOld = await newOnly.Client.GetAsync(oldLink, ct);
            Assert.Equal(HttpStatusCode.BadRequest, unreadableOld.StatusCode);
        }
        finally
        {
            secrets.Delete(recursive: true);
        }
    }

    private static IKey CreateActiveKey(IdentityFixture fixture, DateTimeOffset activates) =>
        fixture.Services.GetRequiredService<IKeyManager>().CreateNewKey(activates, activates.AddDays(90));

    private static async Task<string> RegisterAndReadLinkAsync(IdentityFixture fixture, string email, CancellationToken ct)
    {
        using var registration = await fixture.Client.PostAsJsonAsync("/identity/register", new { email, password = Password }, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        await using AsyncServiceScope scope = fixture.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        string link = await database.Set<ConfirmationRequest>().Where(request => request.RecipientEmail == email)
            .Select(request => request.ConfirmationUrl).SingleAsync(ct);
        return new Uri(link).PathAndQuery;
    }

    private static async Task<HttpResponseMessage> AuthorizeWithCookieAsync(
        IdentityFixture replica, string cookieHeader, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            AuthorizePathOf("replay", "nonce", Challenge(CreateVerifier())));
        request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        return await replica.Client.SendAsync(request, ct);
    }

    private static async Task<string> ReadEncryptedKeyAsync(IdentityDatabase database, Guid keyId, CancellationToken ct)
    {
        string? xml = await database.DataProtectionKeys.Where(key => key.FriendlyName == $"key-{keyId:D}")
            .Select(key => key.Xml).SingleAsync(ct);
        Assert.NotNull(xml);
        XNamespace encryption = "http://www.w3.org/2001/04/xmlenc#";
        Assert.NotEmpty(XElement.Parse(xml).Descendants(encryption + "CipherValue"));
        return xml;
    }

    private static string WriteCertificate(DirectoryInfo secrets, string name, int lifetimeDays = 1)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(lifetimeDays));
        string path = Path.Combine(secrets.FullName, name + ".pfx");
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pkcs12));
        return path;
    }
}
