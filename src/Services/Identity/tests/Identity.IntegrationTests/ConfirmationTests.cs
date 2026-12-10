using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Identity.Infrastructure.Mail;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Identity.IntegrationTests;

public sealed class ConfirmationTests
{
    private const string Email = "confirm@example.org";
    private const string Password = "Original1!";
    private const string OtherPassword = "Replacement2!";
    private const string RegisterPath = "/identity/register";
    private const string ConfirmPath = "/identity/confirm-email";
    private const string ConfirmedMessage = "Email подтверждён";
    private const string SignInMessage = "Вернитесь в приложение и войдите в свою учётную запись.";
    private const string InvalidMessage = "Ссылка недействительна или истекла. Запросите новое письмо";

    [Fact]
    public async Task Confirm_ValidLinkFromMailboxWithoutCookie_ConfirmsAndIsRepeatable()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        ConfirmationMail mail = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);
        string path = new Uri(mail.ConfirmationUrl).PathAndQuery;

        // A separate client has no cookies from registration; the link must work on any browser.
        using HttpClient browser = fixture.CreateClient();
        using HttpResponseMessage first = await browser.GetAsync(path, ct);
        await AssertHtmlAsync(first, HttpStatusCode.OK, ConfirmedMessage, ct);
        Assert.Contains(SignInMessage, await first.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.False(first.Headers.Contains("Set-Cookie"));

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        IdentityUser account = await database.Users.AsNoTracking().SingleAsync(ct);
        Assert.True(account.EmailConfirmed);

        using HttpResponseMessage repeated = await browser.GetAsync(path, ct);
        await AssertHtmlAsync(repeated, HttpStatusCode.OK, ConfirmedMessage, ct);
        Assert.False(repeated.Headers.Contains("Set-Cookie"));

        IdentityUser persisted = await database.Users.AsNoTracking().SingleAsync(ct);
        Assert.True(persisted.EmailConfirmed);
        Assert.Equal(account.ConcurrencyStamp, persisted.ConcurrencyStamp);
    }

    [Fact]
    public async Task Confirm_ConcurrentVisits_BothSucceed()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        var gate = new PauseFirstConfirmation();
        await using var fixture = await IdentityFixture.CreateAsync(ct, interceptor: gate);
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        ConfirmationMail mail = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);
        string path = new Uri(mail.ConfirmationUrl).PathAndQuery;
        Task<HttpResponseMessage> firstRequest = fixture.Client.GetAsync(path, ct);
        HttpResponseMessage second;
        try
        {
            await gate.FirstWriteReached.WaitAsync(ct);
            second = await fixture.Client.GetAsync(path, ct);
        }
        finally
        {
            gate.ReleaseFirstWrite();
        }

        using HttpResponseMessage competing = second;
        using HttpResponseMessage first = await firstRequest;
        await AssertHtmlAsync(competing, HttpStatusCode.OK, ConfirmedMessage, ct);
        await AssertHtmlAsync(first, HttpStatusCode.OK, ConfirmedMessage, ct);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Confirm_InvalidLink_ReturnsBadRequestWithoutChangingAccount(bool unknownUser)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        ConfirmationMail mail = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);
        var query = QueryHelpers.ParseQuery(new Uri(mail.ConfirmationUrl).Query);
        string userId = unknownUser ? Guid.NewGuid().ToString("D") : query["userId"].ToString();
        string token = unknownUser ? query["token"].ToString() : "not-a-valid-token";
        string path = QueryHelpers.AddQueryString(ConfirmPath, new Dictionary<string, string?>
        {
            ["userId"] = userId,
            ["token"] = token,
        });

        using HttpResponseMessage response = await fixture.Client.GetAsync(path, ct);
        await AssertHtmlAsync(response, HttpStatusCode.BadRequest, InvalidMessage, ct);
        await AssertUnconfirmedAsync(fixture, ct);
    }

    [Fact]
    public async Task Confirm_MissingParameters_ReturnsBadRequestWithoutChangingAccount()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using HttpResponseMessage response = await fixture.Client.GetAsync(ConfirmPath, ct);
        await AssertHtmlAsync(response, HttpStatusCode.BadRequest, InvalidMessage, ct);
        await AssertUnconfirmedAsync(fixture, ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Confirm_ExpiredLink_ReturnsBadRequestWithoutChangingAccount(bool confirmed)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct,
            confirmationLifetime: TimeSpan.FromSeconds(confirmed ? 5 : 1));
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        ConfirmationMail mail = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);
        string path = new Uri(mail.ConfirmationUrl).PathAndQuery;
        if (confirmed)
        {
            using HttpResponseMessage confirmation = await fixture.Client.GetAsync(path, ct);
            await AssertHtmlAsync(confirmation, HttpStatusCode.OK, ConfirmedMessage, ct);
        }

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        IdentityUser before = await database.Users.AsNoTracking().SingleAsync(ct);
        Assert.Equal(confirmed, before.EmailConfirmed);

        while (DateTime.UtcNow < mail.ExpiresAtUtc.AddMilliseconds(500))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        }

        using HttpResponseMessage response = await fixture.Client.GetAsync(path, ct);
        await AssertHtmlAsync(response, HttpStatusCode.BadRequest, InvalidMessage, ct);
        IdentityUser persisted = await database.Users.AsNoTracking().SingleAsync(ct);
        Assert.Equal(confirmed, persisted.EmailConfirmed);
        Assert.Equal(before.ConcurrencyStamp, persisted.ConcurrencyStamp);
    }

    [Fact]
    public async Task Register_AfterConfirmedEmail_ReturnsConflictAndLeavesAccountUnchanged()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = deadline.Token;
        await using var fixture = await IdentityFixture.CreateAsync(ct);
        using HttpResponseMessage registration = await RegisterAsync(fixture, Email, Password, ct);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        ConfirmationMail mail = await TestMailbox.WaitForMessageAsync(fixture.MailboxDirectory, ct);
        using HttpResponseMessage confirmation = await fixture.Client.GetAsync(
            new Uri(mail.ConfirmationUrl).PathAndQuery, ct);
        await AssertHtmlAsync(confirmation, HttpStatusCode.OK, ConfirmedMessage, ct);

        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        IdentityUser confirmed = await database.Users.AsNoTracking().SingleAsync(ct);
        string? passwordHash = confirmed.PasswordHash;

        using HttpResponseMessage duplicate = await RegisterAsync(fixture, Email.ToUpperInvariant(), OtherPassword, ct);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using JsonDocument problem = JsonDocument.Parse(await duplicate.Content.ReadAsStringAsync(ct));
        Assert.Equal("email_already_registered", problem.RootElement.GetProperty("code").GetString());

        IdentityUser persisted = await database.Users.AsNoTracking().SingleAsync(ct);
        Assert.True(persisted.EmailConfirmed);
        Assert.Equal(passwordHash, persisted.PasswordHash);
        Assert.Equal(1, await database.Users.CountAsync(ct));
    }

    private static Task<HttpResponseMessage> RegisterAsync(
        IdentityFixture fixture, string email, string password, CancellationToken ct)
    {
        return fixture.Client.PostAsJsonAsync(RegisterPath, new { email, password }, ct);
    }

    private static async Task AssertHtmlAsync(
        HttpResponseMessage response, HttpStatusCode status, string message, CancellationToken ct)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string body = await response.Content.ReadAsStringAsync(ct);
        Assert.Contains(message, body, StringComparison.Ordinal);
    }

    private static async Task AssertUnconfirmedAsync(IdentityFixture fixture, CancellationToken ct)
    {
        await using AsyncServiceScope scope = fixture.CreateScope();
        IdentityDatabase database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        Assert.False((await database.Users.SingleAsync(ct)).EmailConfirmed);
        Assert.Equal(1, await database.Users.CountAsync(ct));
    }

    private sealed class PauseFirstConfirmation : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _firstWriteReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _releaseFirstWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task FirstWriteReached => _firstWriteReached.Task;

        public void ReleaseFirstWrite() => _releaseFirstWrite.TrySetResult();

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is { } database && database.ChangeTracker.Entries<IdentityUser>()
                .Any(entry => entry.State == EntityState.Modified && entry.Entity.EmailConfirmed)
                && _firstWriteReached.TrySetResult())
            {
                await _releaseFirstWrite.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }
}
