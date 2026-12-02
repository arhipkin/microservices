using System.Text;
using Identity.Application;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Identity.Infrastructure;

internal sealed record ConfirmationSettings(Uri GatewayOrigin, TimeSpan Lifetime);

internal sealed class RegistrationStore(
    IdentityDatabase database,
    UserManager<IdentityUser> users,
    ConfirmationSettings confirmation,
    TimeProvider clock,
    ILogger<RegistrationStore> logger) : IRegistrationStore
{
    public async Task<RegistrationResult> CreateWithConfirmationAsync(
        string email, string password, RequestCorrelation correlation, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var account = new IdentityUser { UserName = email, Email = email };
            IdentityResult creation = await users.CreateAsync(account, password);
            if (!creation.Succeeded)
            {
                return creation.Errors.Any(error => error.Code is nameof(IdentityErrorDescriber.DuplicateEmail)
                    or nameof(IdentityErrorDescriber.DuplicateUserName))
                    ? RegistrationResult.EmailAlreadyRegistered
                    : RegistrationResult.InvalidInput;
            }

            DateTime issuedAtUtc = clock.GetUtcNow().UtcDateTime;
            string token = await users.GenerateEmailConfirmationTokenAsync(account);
            string url = QueryHelpers.AddQueryString(
                new Uri(confirmation.GatewayOrigin, "/identity/confirm-email").AbsoluteUri,
                new Dictionary<string, string?>
                {
                    ["userId"] = account.Id,
                    ["token"] = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token)),
                });

            database.ConfirmationOutbox.Add(new ConfirmationRequest
            {
                MessageId = Guid.NewGuid(),
                RecipientEmail = email,
                ConfirmationUrl = url,
                ExpiresAtUtc = issuedAtUtc + confirmation.Lifetime,
                CorrelationId = correlation.Id,
                TraceParent = correlation.TraceParent,
                TraceState = correlation.TraceState,
                NextAttemptAtUtc = issuedAtUtc,
            });

            // The Identity store only tracks the new account. EF commits it and the Outbox row together.
            await database.SaveChangesAsync(ct);
            return RegistrationResult.Created;
        }
        catch (DbUpdateException exception) when (IsDuplicateLogin(exception.InnerException))
        {
            return RegistrationResult.EmailAlreadyRegistered;
        }
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable during registration.");
            return RegistrationResult.DependencyUnavailable;
        }
    }

    private static bool IsDuplicateLogin(Exception? exception)
    {
        return exception switch
        {
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "EmailIndex" or "UserNameIndex" } => true,
            SqliteException { SqliteExtendedErrorCode: 2067 } sqlite =>
                sqlite.Message.Contains("UNIQUE constraint failed: AspNetUsers.NormalizedEmail'", StringComparison.Ordinal)
                || sqlite.Message.Contains("UNIQUE constraint failed: AspNetUsers.NormalizedUserName'", StringComparison.Ordinal),
            _ => false,
        };
    }
}

internal sealed class RegistrationUserStore(IdentityDatabase database, IHttpContextAccessor httpContext)
    : UserStore<IdentityUser>(database)
{
    public override Task<IdentityResult> CreateAsync(IdentityUser user, CancellationToken cancellationToken = default)
    {
        // Stage creation only; account and Outbox must commit together.
        (httpContext.HttpContext?.RequestAborted ?? cancellationToken).ThrowIfCancellationRequested();
        database.Users.Add(user);
        return Task.FromResult(IdentityResult.Success);
    }

    public override Task<IdentityUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken = default)
    {
        return base.FindByNameAsync(normalizedUserName, httpContext.HttpContext?.RequestAborted ?? cancellationToken);
    }

    public override Task<IdentityUser?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default)
    {
        return base.FindByEmailAsync(normalizedEmail, httpContext.HttpContext?.RequestAborted ?? cancellationToken);
    }
}
