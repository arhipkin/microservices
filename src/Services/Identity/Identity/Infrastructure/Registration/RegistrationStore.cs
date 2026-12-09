using System.Text;
using Identity.Application.Registration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Identity.Infrastructure.Registration;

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
            await using var transaction = await database.Database.BeginTransactionAsync(ct);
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

            // The account is saved by UserManager inside this transaction; the Outbox row commits with it.
            await database.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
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
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
                when postgres.ConstraintName is "EmailIndex" or "UserNameIndex" => true,
            SqliteException { SqliteExtendedErrorCode: 2067 } sqlite
                when sqlite.Message.Contains("AspNetUsers.NormalizedEmail", StringComparison.Ordinal)
                    || sqlite.Message.Contains("AspNetUsers.NormalizedUserName", StringComparison.Ordinal) => true,
            _ => false,
        };
    }
}
