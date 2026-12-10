using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Identity.Infrastructure.Mail;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class RegistrationTests
{
    private const string Email = "reader@example.org";
    private const string Password = "Original1!";
    private const string OtherPassword = "Replacement2!";
    private const string RegistrationPath = "/identity/register";

    [Fact]
    public async Task Register_ValidCredentials_StoresUnconfirmedAccountAndDeliversStandardLink()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Microsoft.AspNetCore",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.PropagationData,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.PropagationData,
        };
        ActivitySource.AddActivityListener(listener);
        Guid correlation = Guid.NewGuid();
        string traceId = ActivityTraceId.CreateRandom().ToHexString();
        using var request = new HttpRequestMessage(HttpMethod.Post, RegistrationPath)
        {
            Content = JsonContent.Create(new { email = Email, password = Password }),
        };
        request.Headers.Host = "untrusted.example";
        request.Headers.Add("X-Forwarded-Host", "also-untrusted.example");
        request.Headers.Add("X-Correlation-ID", correlation.ToString("D"));
        request.Headers.Add("traceparent", $"00-{traceId}-0123456789abcdef-01");
        request.Headers.Add("tracestate", "vendor=value");
        DateTime before = DateTime.UtcNow;
        using HttpResponseMessage response = await fixture.Client.SendAsync(request, ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        DateTime after = DateTime.UtcNow;
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("message").GetString()));

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        UserManager<IdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        IdentityUser account = await database.Users.SingleAsync(ct);
        Assert.Equal(Email, account.Email);
        Assert.False(account.EmailConfirmed);
        Assert.Empty(await users.GetRolesAsync(account));
        Assert.NotEqual(Password, account.PasswordHash);
        Assert.True(await users.CheckPasswordAsync(account, Password));
        ConfirmationRequest outbox = await database.ConfirmationOutbox.SingleAsync(ct);
        Assert.Equal(correlation, outbox.CorrelationId);
        Assert.True(ActivityContext.TryParse(outbox.TraceParent, outbox.TraceState, out ActivityContext storedTrace));
        Assert.Equal(traceId, storedTrace.TraceId.ToHexString());
        Assert.Equal("vendor=value", storedTrace.TraceState);

        ConfirmationMail mail = await ReadMailAsync(fixture.MailboxDirectory, outbox.MessageId, ct);
        Assert.Equal(Email, mail.RecipientEmail);
        Assert.Equal(outbox.ConfirmationUrl, mail.ConfirmationUrl);
        Assert.Equal(outbox.ExpiresAtUtc, mail.ExpiresAtUtc);
        Assert.Equal(DateTimeKind.Utc, mail.ExpiresAtUtc.Kind);
        Assert.InRange(mail.ExpiresAtUtc, before.AddHours(24), after.AddHours(24));

        var url = new Uri(mail.ConfirmationUrl);
        Assert.Equal("https://gateway.example/identity/confirm-email", url.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(url.Query);
        Assert.Equal(account.Id, query["userId"].ToString());
        string token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(query["token"].ToString()));
        Assert.True(await users.VerifyUserTokenAsync(account, users.Options.Tokens.EmailConfirmationTokenProvider,
            UserManager<IdentityUser>.ConfirmEmailTokenPurpose, token));
    }

    [Theory]
    [InlineData("{\"email\":")]
    [InlineData("{\"email\":\"bad address\",\"password\":\"Password1!\"}")]
    [InlineData("{\"email\":\"reader@example.org\"}")]
    [InlineData("{\"email\":\"reader@example.org\",\"password\":\"password\"}")]
    public async Task Register_InvalidInput_ReturnsProblemWithoutWriting(string json)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await fixture.Client.PostAsync(RegistrationPath, content, ct);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input", ct);
        await AssertEmptyAsync(fixture, ct);
    }

    [Fact]
    public async Task Register_Disabled_ReturnsForbiddenWithoutWriting()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, enabled: false);
        using HttpResponseMessage response = await RegisterAsync(fixture, Email, Password, ct);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "registration_disabled", ct);
        await AssertEmptyAsync(fixture, ct);
    }

    [Fact]
    public async Task Register_DatabaseUnavailable_ReturnsServiceUnavailableButLivenessRemainsHealthy()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, unavailable: true);
        using HttpResponseMessage response = await RegisterAsync(fixture, Email, Password, ct);
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "dependency_unavailable", ct);
        using HttpResponseMessage live = await fixture.Client.GetAsync("/health/live", ct);
        using HttpResponseMessage ready = await fixture.Client.GetAsync("/health/ready", ct);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Register_TakenEmail_DoesNotChangePasswordOrConfirmation(bool confirmed)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using HttpResponseMessage first = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        IdentityUser existing = await database.Users.SingleAsync(ct);
        string? passwordHash = existing.PasswordHash;
        if (confirmed)
        {
            existing.EmailConfirmed = true;
            await database.SaveChangesAsync(ct);
        }

        using HttpResponseMessage duplicate = await RegisterAsync(fixture, Email.ToUpperInvariant(), OtherPassword, ct);
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "email_already_registered", ct, "Указанный email уже занят");
        IdentityUser persisted = await database.Users.AsNoTracking().SingleAsync(ct);
        Assert.Equal(confirmed, persisted.EmailConfirmed);
        Assert.Equal(passwordHash, persisted.PasswordHash);
        Assert.Equal(1, await database.ConfirmationOutbox.CountAsync(ct));
    }

    [Fact]
    public async Task Register_ParallelAttempts_OnlyOneAccountAndOutboxRowCommit()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        var race = new ConcurrentPostgresInserts();
        await using var fixture = await IdentityFixture.CreateAsync(ct, interceptor: race);

        HttpResponseMessage[] responses = await Task.WhenAll(RegisterAsync(fixture, Email, Password, ct),
            RegisterAsync(fixture, Email.ToUpperInvariant(), OtherPassword, ct));
        using HttpResponseMessage created = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        using HttpResponseMessage conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        await AssertProblemAsync(conflict, HttpStatusCode.Conflict, "email_already_registered", ct);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        if (database is PostgresIdentityDatabase)
        {
            Assert.Equal(2, race.Arrivals);
        }

        IdentityUser winner = await database.Users.SingleAsync(ct);
        Assert.Equal(winner.Email, (await database.ConfirmationOutbox.SingleAsync(ct)).RecipientEmail);
    }

    [Fact]
    public async Task Register_BeforeCommitFailure_RollsBackBothWritesAndAllowsNewRegistration()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        var failure = new FailCommit();
        await using var fixture = await IdentityFixture.CreateAsync(ct, interceptor: failure);
        failure.Armed = true;
        using HttpResponseMessage failed = await RegisterAsync(fixture, Email, Password, ct);
        await AssertProblemAsync(failed, HttpStatusCode.InternalServerError, "internal_error", ct);
        await AssertEmptyAsync(fixture, ct);

        using HttpResponseMessage retry = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
    }

    [Fact]
    public async Task Register_TemporaryMailboxFailure_RetriesTheSameMessageAfterHttpSuccess()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = deadline.Token;
        var mailbox = new FailFirstDelivery();
        await using var fixture = await IdentityFixture.CreateAsync(ct, mailbox: mailbox);
        using HttpResponseMessage response = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        ConfirmationMail firstAttempt = await mailbox.Attempts.Reader.ReadAsync(ct);
        mailbox.FailDelivery.TrySetResult();
        ConfirmationMail retry = await mailbox.Attempts.Reader.ReadAsync(ct);
        Assert.Equal(firstAttempt, retry);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.False((await database.Users.SingleAsync(ct)).EmailConfirmed);
        ConfirmationRequest stored = await database.ConfirmationOutbox.SingleAsync(ct);
        Assert.Equal(retry.MessageId, stored.MessageId);
        Assert.NotEqual(Guid.Empty, stored.CorrelationId);
    }

    private static Task<HttpResponseMessage> RegisterAsync(IdentityFixture fixture, string email, string password, CancellationToken ct)
    {
        return fixture.Client.PostAsJsonAsync(RegistrationPath, new { email, password }, ct);
    }

    private static async Task<ConfirmationMail> ReadMailAsync(string directory, Guid id, CancellationToken ct)
    {
        string file = Path.Combine(directory, $"{id:D}.json");
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (!File.Exists(file))
        {
            await timer.WaitForNextTickAsync(ct);
        }

        await using FileStream stream = File.OpenRead(file);
        ConfirmationMail? mail = await JsonSerializer.DeserializeAsync<ConfirmationMail>(stream, JsonSerializerOptions.Web, ct);
        return Assert.IsType<ConfirmationMail>(mail);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code,
        CancellationToken ct, string? expectedDetail = null)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal((int)status, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        if (expectedDetail is not null)
        {
            Assert.Equal(expectedDetail, problem.RootElement.GetProperty("detail").GetString());
        }
    }

    private static async Task AssertEmptyAsync(IdentityFixture fixture, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.False(await database.Users.AnyAsync(ct));
        Assert.False(await database.ConfirmationOutbox.AnyAsync(ct));
        Assert.False(Directory.Exists(fixture.MailboxDirectory));
    }

    private sealed class ConcurrentPostgresInserts : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _bothReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;

        public int Arrivals => Volatile.Read(ref _arrivals);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            // SQLite takes its write lock at transaction start, so a barrier here would deadlock it.
            if (eventData.Context is PostgresIdentityDatabase database
                && database.ChangeTracker.Entries<IdentityUser>().Any(entry => entry.State == EntityState.Added))
            {
                if (Interlocked.Increment(ref _arrivals) == 2)
                {
                    _bothReached.TrySetResult();
                }

                // UserManager's store does not expose the HTTP cancellation token on SaveChanges.
                await _bothReached.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return result;
        }
    }

    private sealed class FailCommit : DbTransactionInterceptor
    {
        public bool Armed { get; set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (Armed)
            {
                Armed = false;
                throw new InvalidOperationException("Test failure before commit.");
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class FailFirstDelivery : IConfirmationMailbox
    {
        public Channel<ConfirmationMail> Attempts { get; } = Channel.CreateUnbounded<ConfirmationMail>();
        public TaskCompletionSource FailDelivery { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _first = true;

        public async Task DeliverAsync(ConfirmationMail mail, CancellationToken ct)
        {
            await Attempts.Writer.WriteAsync(mail, ct);
            if (_first)
            {
                _first = false;
                await FailDelivery.Task.WaitAsync(ct);
                throw new IOException("Test mailbox temporarily unavailable.");
            }
        }
    }
}
