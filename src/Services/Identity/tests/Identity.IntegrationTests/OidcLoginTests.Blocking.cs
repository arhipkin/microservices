using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Identity.Api.Administration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Identity.IntegrationTests;

public sealed partial class OidcLoginTests
{
    private const string BlockingAdminEmail = "operator@example.org";

    [Fact]
    public async Task AccountBlocking_OnlyAnAdministratorCanChangeAccountState()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct);
        var administrator = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        var target = await CreateAccountAsync(fixture, "pending@example.org", Password, confirmed: false, ct);
        Guid version = await SeedAccountStateAsync(fixture, target.Id, ct);
        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, new CookieJar(), verifier, ct);
        string token = (await ExchangeAdminAsync(fixture, code, verifier, secret, ct)).AccessToken!;

        string publicVerifier = CreateVerifier();
        string publicCode = await SignInAndGetCodeAsync(fixture, new CookieJar(), "public", "nonce", publicVerifier, ct);
        string publicToken = (await ExchangeAsync(fixture, publicCode, publicVerifier, ct)).AccessToken!;
        using var forbidden = await SetBlockingAsync(fixture, token, target.Id, "block", ct);
        await AdminAccountSearchTests.AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, "insufficient_permissions", ct);

        await AssignAdministratorAsync(fixture, administrator.Id, ct);
        using var wrongAudience = await SetBlockingAsync(fixture, publicToken, target.Id, "block", ct);
        await AdminAccountSearchTests.AssertProblemAsync(wrongAudience, HttpStatusCode.Unauthorized, "invalid_token", ct);
        await AssertAccountStateAsync(fixture, target.Id, blocked: false, version, ct);
        Assert.Empty(await ReadBlockingAuditAsync(fixture, target.Id, ct));
        foreach (string action in new[] { "block", "unblock" })
        {
            using var missing = await SetBlockingAsync(fixture, token, "missing", action, ct);
            await AdminAccountSearchTests.AssertProblemAsync(missing, HttpStatusCode.NotFound, "account_not_found", ct);
        }

        await AssertBlockingStatusAsync(fixture, token, target.Id, "unblock", ct);
        await AssertBlockingStatusAsync(fixture, token, target.Id, "block", ct);
        await AssertBlockingStatusAsync(fixture, token, target.Id, "unblock", ct);
        using var search = await SearchAsync(fixture, token, "pending@example.org", ct);
        Assert.Equal(new SearchAccountResponse(target.Id, false),
            await search.Content.ReadFromJsonAsync<SearchAccountResponse>(ct));
        var jar = new CookieJar();
        var (csrf, flow) = await StartPasswordEntryAsync(fixture, jar, ct);
        using var rejected = await SubmitLoginAsync(fixture, jar, csrf, flow, "pending@example.org", Password, ct);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
    }

    [Fact]
    public async Task AccountBlocking_RevokesTwoSessionsAndAuditsOnlyActualTransitions()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct);
        var target = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        Guid original = await SeedAccountStateAsync(fixture, target.Id, ct);
        var (adminId, adminToken) = await CreateBlockingAdministratorAsync(fixture, secret, ct);
        var laptop = new CookieJar();
        var phone = new CookieJar();
        var sessions = new List<(CookieJar Jar, string AccessToken)>();
        foreach (var jar in new[] { laptop, phone })
        {
            string verifier = CreateVerifier();
            string code = await SignInAndGetCodeAsync(fixture, jar, "active", "nonce", verifier, ct);
            string token = (await ExchangeAsync(fixture, code, verifier, ct)).AccessToken!;
            sessions.Add((jar, token));
            using var active = await GetUserInfoAsync(fixture, jar, token, ct);
            Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        }

        string pendingVerifier = CreateVerifier();
        string pendingCode = await AuthorizeWithoutPasswordAsync(fixture, phone, "pending", "nonce", pendingVerifier, ct);
        Guid blockCorrelation = Guid.NewGuid();
        Guid unblockCorrelation = Guid.NewGuid();
        await AssertBlockingStatusAsync(fixture, adminToken, target.Id, "block", ct, blockCorrelation);
        await Task.WhenAll(
            AssertBlockingStatusAsync(fixture, adminToken, target.Id, "block", ct),
            AssertBlockingStatusAsync(fixture, adminToken, target.Id, "block", ct));
        Guid blockedVersion;
        await using (var scope = fixture.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
            var blocked = await db.AccountStates.SingleAsync(state => state.UserId == target.Id, ct);
            Assert.True(blocked.IsBlocked);
            blockedVersion = blocked.RevocationVersion;
            Assert.True(blockedVersion.CompareTo(original) > 0);
        }
        foreach (var (jar, token) in sessions)
        {
            using var denied = await GetUserInfoAsync(fixture, jar, token, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }

        var newBrowser = new CookieJar();
        var (csrf, flow) = await StartPasswordEntryAsync(fixture, newBrowser, ct);
        using var blockedLogin = await SubmitLoginAsync(fixture, newBrowser, csrf, flow, Password, ct);
        Assert.Equal(HttpStatusCode.OK, blockedLogin.StatusCode);

        await AssertBlockingStatusAsync(fixture, adminToken, target.Id, "unblock", ct, unblockCorrelation);
        await AssertBlockingStatusAsync(fixture, adminToken, target.Id, "unblock", ct);
        await AssertAccountStateAsync(fixture, target.Id, blocked: false, blockedVersion, ct);
        foreach (var (jar, token) in sessions)
        {
            using var denied = await GetUserInfoAsync(fixture, jar, token, ct);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            await StartPasswordEntryAsync(fixture, jar, ct);
        }

        using var staleCode = await TokenRequestAsync(fixture, pendingCode, pendingVerifier, ct);
        await AssertOAuthErrorAsync(staleCode, "invalid_grant", ct);
        string newVerifier = CreateVerifier();
        string newCode = await SignInAndGetCodeAsync(fixture, laptop, "fresh", "nonce", newVerifier, ct);
        string newToken = (await ExchangeAsync(fixture, newCode, newVerifier, ct)).AccessToken!;
        using var userInfo = await GetUserInfoAsync(fixture, laptop, newToken, ct);
        Assert.Equal(HttpStatusCode.OK, userInfo.StatusCode);

        var audit = await ReadBlockingAuditAsync(fixture, target.Id, ct);
        Assert.Collection(audit,
            entry => AssertBlockingAudit(entry, "block_account", blockCorrelation, adminId, target.Id),
            entry => AssertBlockingAudit(entry, "unblock_account", unblockCorrelation, adminId, target.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AccountBlocking_RejectsPasswordCheckThatStartedBeforeBlockAndUnblock(bool hasState)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var gate = new PausePasswordVerification(ct);
        await using var fixture = await CreateAdminFixtureAsync(secret, ct, passwordHasher: gate);
        var target = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        if (hasState)
        {
            await SeedAccountStateAsync(fixture, target.Id, ct);
        }
        var (_, adminToken) = await CreateBlockingAdministratorAsync(fixture, secret, ct);
        var jar = new CookieJar();
        var (csrf, flow) = await StartPasswordEntryAsync(fixture, jar, ct);
        var login = Task.Run(() => SubmitLoginAsync(fixture, jar, csrf, flow, Password, ct), ct);
        try
        {
            await gate.Entered.Task.WaitAsync(ct);
            await AssertBlockingStatusAsync(fixture, adminToken, target.Id, "block", ct);
            await AssertBlockingStatusAsync(fixture, adminToken, target.Id, "unblock", ct);
        }
        finally
        {
            gate.Resume.TrySetResult();
        }

        using var rejected = await login;
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        await using var scope = fixture.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.False(await db.IdentitySessions.AnyAsync(session => session.UserId == target.Id, ct));
        Assert.True(await db.AuditEntries.AnyAsync(entry => entry.TargetId == target.Id &&
            entry.Action == "login" && entry.Outcome == "failed", ct));
    }

    [Theory]
    [InlineData("block")]
    [InlineData("unblock")]
    public async Task AccountBlocking_FailedCommitRollsBackStateAndAudit(string action)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        CancellationToken ct = deadline.Token;
        Guid failedCorrelation = Guid.NewGuid();
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var fixture = await CreateAdminFixtureAsync(secret, ct,
            databaseFailure: new FailBlockingCommit(failedCorrelation));
        var target = await CreateAccountAsync(fixture, Email, Password, confirmed: true, ct);
        Guid version = await SeedAccountStateAsync(fixture, target.Id, ct);
        var (_, adminToken) = await CreateBlockingAdministratorAsync(fixture, secret, ct);
        bool wasBlocked = action == "unblock";
        if (wasBlocked)
        {
            await AssertBlockingStatusAsync(fixture, adminToken, target.Id, "block", ct);
            await using var scope = fixture.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
            version = await db.AccountStates.Where(state => state.UserId == target.Id)
                .Select(state => state.RevocationVersion).SingleAsync(ct);
        }

        using var unavailable = await SetBlockingAsync(fixture, adminToken, target.Id, action, ct, failedCorrelation);
        await AdminAccountSearchTests.AssertProblemAsync(unavailable, HttpStatusCode.ServiceUnavailable,
            "dependency_unavailable", ct);
        await AssertAccountStateAsync(fixture, target.Id, wasBlocked, version, ct);
        Assert.DoesNotContain(await ReadBlockingAuditAsync(fixture, target.Id, ct),
            entry => entry.CorrelationId == failedCorrelation);
        await AssertBlockingStatusAsync(fixture, adminToken, target.Id, action, ct);
    }

    private static async Task<(string AccountId, string Token)> CreateBlockingAdministratorAsync(
        IdentityFixture fixture, string secret, CancellationToken ct)
    {
        var admin = await CreateAccountAsync(fixture, BlockingAdminEmail, Password, confirmed: true, ct);
        await AssignAdministratorAsync(fixture, admin.Id, ct);
        string verifier = CreateVerifier();
        string code = await AuthorizeAdminAsync(fixture, new CookieJar(), verifier, ct, BlockingAdminEmail);
        return (admin.Id, (await ExchangeAdminAsync(fixture, code, verifier, secret, ct)).AccessToken!);
    }

    private static async Task<(string Token, string Flow)> StartPasswordEntryAsync(
        IdentityFixture fixture, CookieJar jar, CancellationToken ct)
    {
        using var challenge = await SendAsync(fixture, jar, HttpMethod.Get,
            AuthorizePathOf("challenge", "nonce", Challenge(CreateVerifier())), ct: ct);
        Assert.Equal(HttpStatusCode.Found, challenge.StatusCode);
        string location = LocationPath(challenge);
        Assert.False(challenge.Headers.Location!.IsAbsoluteUri);
        Assert.StartsWith(LoginPath, location, StringComparison.Ordinal);
        using var page = await SendAsync(fixture, jar, HttpMethod.Get, location, ct: ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        return await ReadLoginFormAsync(page, ct);
    }

    private static async Task<List<AuditEntry>> ReadBlockingAuditAsync(IdentityFixture fixture, string accountId,
        CancellationToken ct)
    {
        await using var scope = fixture.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        return await db.AuditEntries.Where(entry => entry.TargetId == accountId &&
            (entry.Action == "block_account" || entry.Action == "unblock_account"))
            .OrderBy(entry => entry.OccurredAtUtc).ToListAsync(ct);
    }

    private static void AssertBlockingAudit(AuditEntry entry, string action, Guid correlation, string actor, string target)
    {
        Assert.Equal(action, entry.Action);
        Assert.Equal("succeeded", entry.Outcome);
        Assert.Equal(correlation, entry.CorrelationId);
        Assert.Equal(actor, entry.ActorId);
        Assert.Equal(target, entry.TargetId);
    }

    private sealed class FailBlockingCommit(Guid correlationId) : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<AuditEntry>().Any(entry => entry.Entity.CorrelationId == correlationId))
            {
                throw new SqliteException("Simulated transient database failure before commit.", 10);
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class PausePasswordVerification(CancellationToken deadline) : PasswordHasher<IdentityUser>
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override PasswordVerificationResult VerifyHashedPassword(IdentityUser user, string hashedPassword,
            string providedPassword)
        {
            if (user.Email == Email)
            {
                Entered.TrySetResult();
                Resume.Task.WaitAsync(deadline).GetAwaiter().GetResult();
            }

            return base.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }

    private static async Task AssertBlockingStatusAsync(IdentityFixture fixture, string token, string accountId,
        string action, CancellationToken ct, Guid? correlationId = null)
    {
        using var response = await SetBlockingAsync(fixture, token, accountId, action, ct, correlationId);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(ct));
    }

    private static async Task<HttpResponseMessage> SetBlockingAsync(IdentityFixture fixture, string token, string accountId,
        string action, CancellationToken ct, Guid? correlationId = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{HttpsOrigin}/internal/admin/accounts/{accountId}/{action}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (correlationId is { } id)
        {
            request.Headers.Add("X-Correlation-ID", id.ToString("D"));
        }

        return await fixture.Client.SendAsync(request, ct);
    }
}
