using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Identity.Infrastructure.Mail;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class ResendConfirmationTests
{
    private const string Email = "resend@example.org";
    private const string Password = "Original1!";
    private const string RegisterPath = "/identity/register";
    private const string ResendPath = "/identity/resend-confirmation";
    private const string NeutralMessage = "Если адрес ожидает подтверждения, проверьте почту";
    private const string ConfirmedMessage = "Email подтверждён";

    [Theory]
    [InlineData("unknown")]
    [InlineData("confirmed")]
    [InlineData("pending")]
    public async Task Resend_NonQueuedAddresses_ReturnTheSameNeutralMessage(string state)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, resendPause: TimeSpan.FromHours(1));
        int expectedOutbox = 0;
        if (state is not "unknown")
        {
            using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
            Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
            expectedOutbox = 1;
            if (state is "confirmed")
            {
                ConfirmationMail mail = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);
                using HttpResponseMessage confirmation = await fixture.Client.GetAsync(
                    new Uri(mail.ConfirmationUrl).PathAndQuery, ct);
                Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
            }
        }

        string requestedEmail = state is "unknown" ? "missing@example.org" : Email;
        using HttpResponseMessage response = await ResendAsync(fixture, requestedEmail, ct);
        await AssertNeutralAsync(response, ct);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.Equal(expectedOutbox, await database.ConfirmationOutbox.CountAsync(ct));
    }

    [Fact]
    public async Task Resend_AfterUpgrade_HonorsPauseForExistingPendingAccount()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, resendPause: TimeSpan.FromHours(1),
            initializeDatabase: async (services, token) =>
            {
                IdentityDatabase database = services.GetRequiredService<IdentityDatabase>();
                IMigrator migrator = database.GetService<IMigrator>();
                await migrator.MigrateAsync("InitialIdentity", token);

                var account = new IdentityUser(Email) { Email = Email };
                var users = services.GetRequiredService<UserManager<IdentityUser>>();
                Assert.True((await users.CreateAsync(account, Password)).Succeeded);
                DateTime now = DateTime.UtcNow;
                database.ConfirmationOutbox.Add(new ConfirmationRequest
                {
                    MessageId = Guid.NewGuid(),
                    RecipientEmail = Email,
                    ConfirmationUrl = "https://gateway.example/identity/confirm-email",
                    ExpiresAtUtc = now.AddDays(1),
                    NextAttemptAtUtc = now,
                });
                await database.SaveChangesAsync(token);
                await migrator.MigrateAsync(cancellationToken: token);
            });

        using HttpResponseMessage response = await ResendAsync(fixture, Email, ct);
        await AssertNeutralAsync(response, ct);
        Assert.Equal(1, await CountOutboxAsync(fixture, ct));
    }

    [Fact]
    public async Task Resend_ConfirmationCommitsBeforeQueueing_ReturnsNeutralWithoutNewMessage()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        var gate = new ResendReadGate();
        await using var fixture = await IdentityFixture.CreateAsync(ct, interceptor: gate, resendPause: TimeSpan.Zero);
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        ConfirmationMail first = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);

        gate.Arm(1);
        Task<HttpResponseMessage> resend = ResendAsync(fixture, Email, ct);
        try
        {
            await gate.Arrived.WaitAsync(ct);
            using HttpResponseMessage confirmation = await fixture.Client.GetAsync(new Uri(first.ConfirmationUrl).PathAndQuery, ct);
            await AssertHtmlAsync(confirmation, HttpStatusCode.OK, ConfirmedMessage, ct);
        }
        finally
        {
            gate.Release();
        }

        using HttpResponseMessage response = await resend;
        await AssertNeutralAsync(response, ct);
        Assert.Equal(1, await CountOutboxAsync(fixture, ct));
    }

    [Fact]
    public async Task Resend_ConcurrentRequests_QueueExactlyOneNewMessage()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        var gate = new ResendReadGate();
        await using var fixture = await IdentityFixture.CreateAsync(ct, interceptor: gate, resendPause: TimeSpan.FromHours(1));
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
            DateTime past = DateTime.UtcNow.AddHours(-2);
            await database.ConfirmationThrottles.ExecuteUpdateAsync(row => row.SetProperty(x => x.LastRequestedAtUtc, past), ct);
        }

        gate.Arm(2);
        using HttpClient fromAnotherBrowser = fixture.CreateClient();
        Task<HttpResponseMessage> first = ResendAsync(fixture, Email, ct);
        Task<HttpResponseMessage> second = fromAnotherBrowser.PostAsJsonAsync(ResendPath, new { email = Email }, ct);
        try
        {
            await gate.Arrived.WaitAsync(ct);
        }
        finally
        {
            gate.Release();
        }

        using HttpResponseMessage firstResponse = await first;
        using HttpResponseMessage secondResponse = await second;
        await AssertNeutralAsync(firstResponse, ct);
        await AssertNeutralAsync(secondResponse, ct);
        Assert.Equal(2, await CountOutboxAsync(fixture, ct));
    }

    [Fact]
    public async Task Resend_WithinPause_ReturnsNeutralWithoutNewOutboxOrMessage()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, resendPause: TimeSpan.FromHours(1));
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);

        using HttpResponseMessage response = await ResendAsync(fixture, Email, ct);
        await AssertNeutralAsync(response, ct);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.Equal(1, await database.ConfirmationOutbox.CountAsync(ct));
        Assert.Equal(1, TestMailbox.Count(fixture.MailboxDirectory));
    }

    [Fact]
    public async Task Resend_AfterPause_QueuesNewMessageAndBothLinksConfirm()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, resendPause: TimeSpan.FromSeconds(1));
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        ConfirmationMail first = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);

        await Task.Delay(TimeSpan.FromMilliseconds(1300), ct);

        using HttpResponseMessage response = await ResendAsync(fixture, Email, ct);
        await AssertNeutralAsync(response, ct);

        IReadOnlyList<ConfirmationMail> messages = await TestMailbox.WaitForMessagesAsync(fixture.MailboxDirectory, 2, ct);
        Assert.Equal(2, messages.Count);
        ConfirmationMail second = messages.Single(message => message.MessageId != first.MessageId);
        Assert.True(second.ExpiresAtUtc > first.ExpiresAtUtc);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.Equal(2, await database.ConfirmationOutbox.CountAsync(ct));

        using HttpClient browser = fixture.CreateClient();
        using HttpResponseMessage firstConfirmation = await browser.GetAsync(
            new Uri(first.ConfirmationUrl).PathAndQuery, ct);
        await AssertHtmlAsync(firstConfirmation, HttpStatusCode.OK, ConfirmedMessage, ct);
        using HttpResponseMessage secondConfirmation = await browser.GetAsync(
            new Uri(second.ConfirmationUrl).PathAndQuery, ct);
        await AssertHtmlAsync(secondConfirmation, HttpStatusCode.OK, ConfirmedMessage, ct);

        IdentityUser account = await database.Users.AsNoTracking().SingleAsync(ct);
        Assert.True(account.EmailConfirmed);
    }

    [Fact]
    public async Task Resend_CommitFailure_RollsBackPauseAndRequestThenRetrySucceeds()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        var failure = new FailCommit();
        await using var fixture = await IdentityFixture.CreateAsync(ct,
            interceptor: failure, resendPause: TimeSpan.FromSeconds(1));
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);
        await Task.Delay(TimeSpan.FromMilliseconds(1300), ct);
        DateTime lastRequested = await ReadThrottleAsync(fixture, ct);

        failure.Armed = true;
        using HttpResponseMessage failed = await ResendAsync(fixture, Email, ct);
        await AssertProblemAsync(failed, HttpStatusCode.InternalServerError, "internal_error", ct);

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
            Assert.Equal(1, await database.ConfirmationOutbox.CountAsync(ct));
            ConfirmationThrottle stored = await database.ConfirmationThrottles.AsNoTracking().SingleAsync(ct);
            Assert.Equal(lastRequested, stored.LastRequestedAtUtc);
        }

        using HttpResponseMessage retry = await ResendAsync(fixture, Email, ct);
        await AssertNeutralAsync(retry, ct);
        IReadOnlyList<ConfirmationMail> messages = await TestMailbox.WaitForMessagesAsync(fixture.MailboxDirectory, 2, ct);
        Assert.Equal(2, messages.Count);
    }

    [Fact]
    public async Task Resend_TemporaryMailboxFailure_KeepsNeutralResponseAndRetriesSameMessage()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        var mailbox = new FailSecondDelivery();
        await using var fixture = await IdentityFixture.CreateAsync(ct, mailbox: mailbox, resendPause: TimeSpan.FromSeconds(1));
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        ConfirmationMail registrationMail = await mailbox.Attempts.Reader.ReadAsync(ct);
        await Task.Delay(TimeSpan.FromMilliseconds(1300), ct);

        using HttpResponseMessage response = await ResendAsync(fixture, Email, ct);
        await AssertNeutralAsync(response, ct);

        var attempts = new List<ConfirmationMail>(2);
        for (int i = 0; i < 2; i++)
        {
            attempts.Add(await mailbox.Attempts.Reader.ReadAsync(ct));
        }

        Assert.NotEqual(registrationMail.MessageId, attempts[0].MessageId);
        Assert.Equal(attempts[0].MessageId, attempts[1].MessageId);
        Assert.Equal(attempts[0].ConfirmationUrl, attempts[1].ConfirmationUrl);
        Assert.Equal(attempts[0].ExpiresAtUtc, attempts[1].ExpiresAtUtc);
    }

    [Theory]
    [InlineData("{\"email\":")]
    [InlineData("{\"email\":\"not-an-email\"}")]
    public async Task Resend_InvalidInput_ReturnsProblemWithoutWrites(string json)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await fixture.Client.PostAsync(ResendPath, content, ct);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input", ct);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.False(await database.Users.AnyAsync(ct));
        Assert.False(await database.ConfirmationOutbox.AnyAsync(ct));
        Assert.False(await database.ConfirmationThrottles.AnyAsync(ct));
    }

    [Fact]
    public async Task Resend_DatabaseUnavailable_ReturnsServiceUnavailableProblem()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct, unavailable: true);
        using HttpResponseMessage response = await ResendAsync(fixture, Email, ct);
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "dependency_unavailable", ct);
    }

    private static Task<HttpResponseMessage> RegisterAsync(
        IdentityFixture fixture, string email, string password, CancellationToken ct)
    {
        return fixture.Client.PostAsJsonAsync(RegisterPath, new { email, password }, ct);
    }

    private static Task<HttpResponseMessage> ResendAsync(IdentityFixture fixture, string email, CancellationToken ct)
    {
        return fixture.Client.PostAsJsonAsync(ResendPath, new { email }, ct);
    }

    private static async Task<DateTime> ReadThrottleAsync(IdentityFixture fixture, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        ConfirmationThrottle throttle = await database.ConfirmationThrottles.AsNoTracking().SingleAsync(ct);
        return throttle.LastRequestedAtUtc;
    }

    private static async Task<int> CountOutboxAsync(IdentityFixture fixture, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        return await database.ConfirmationOutbox.CountAsync(ct);
    }

    private static async Task AssertNeutralAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal(NeutralMessage, body.RootElement.GetProperty("message").GetString());
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code,
        CancellationToken ct)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal((int)status, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task AssertHtmlAsync(
        HttpResponseMessage response, HttpStatusCode status, string message, CancellationToken ct)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(message, await response.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
    }

    private sealed class ResendReadGate : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _remaining;

        public Task Arrived => _arrived.Task;
        public void Arm(int count) => Volatile.Write(ref _remaining, count);
        public void Release() => _release.TrySetResult();

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("\"ConfirmationThrottles\"", StringComparison.Ordinal) &&
                command.CommandText.StartsWith("SELECT", StringComparison.Ordinal) && Volatile.Read(ref _remaining) > 0)
            {
                if (Interlocked.Decrement(ref _remaining) == 0)
                {
                    _arrived.TrySetResult();
                }

                await _release.Task.WaitAsync(cancellationToken);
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

    private sealed class FailSecondDelivery : IConfirmationMailbox
    {
        private int _deliveries;

        public Channel<ConfirmationMail> Attempts { get; } = Channel.CreateUnbounded<ConfirmationMail>();

        public async Task DeliverAsync(ConfirmationMail mail, CancellationToken ct)
        {
            await Attempts.Writer.WriteAsync(mail, ct);
            if (Interlocked.Increment(ref _deliveries) == 2)
            {
                throw new IOException("Test mailbox temporarily unavailable.");
            }
        }
    }
}
