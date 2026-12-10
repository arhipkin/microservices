using Identity.Application.Registration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Identity.Infrastructure.Registration;

internal sealed class ResendConfirmationStore(
    IdentityDatabase database,
    UserManager<IdentityUser> users,
    ConfirmationSettings confirmation,
    ConfirmationRequestFactory requests,
    TimeProvider clock,
    ILogger<ResendConfirmationStore> logger) : IResendConfirmationStore
{
    public async Task<ResendConfirmationResult> ResendAsync(
        string email, RequestCorrelation correlation, CancellationToken ct)
    {
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(ct);
            IdentityUser? account = await users.FindByEmailAsync(email);
            if (account is null || account.EmailConfirmed)
            {
                // Unknown and already confirmed addresses are answered without any write.
                return ResendConfirmationResult.Neutral;
            }

            DateTime issuedAtUtc = clock.GetUtcNow().UtcDateTime;
            ConfirmationThrottle? throttle = await database.ConfirmationThrottles.FindAsync([account.Id], ct);
            if (throttle is not null && issuedAtUtc - throttle.LastRequestedAtUtc < confirmation.ResendPause)
            {
                return ResendConfirmationResult.Neutral;
            }

            ConfirmationRequest request = await requests.CreateAsync(
                account, account.Email ?? email, issuedAtUtc, correlation);
            database.ConfirmationOutbox.Add(request);
            if (throttle is null)
            {
                database.ConfirmationThrottles.Add(new ConfirmationThrottle
                {
                    UserId = account.Id,
                    LastRequestedAtUtc = issuedAtUtc,
                    Version = Guid.NewGuid(),
                });
            }
            else
            {
                throttle.LastRequestedAtUtc = issuedAtUtc;
                throttle.Version = Guid.NewGuid();
            }

            // The pause accounting and the new Outbox request commit or roll back together.
            await database.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return ResendConfirmationResult.Neutral;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another concurrent request already advanced the pause; that request owns the new message.
            return ResendConfirmationResult.Neutral;
        }
        catch (DbUpdateException exception) when (IsDuplicateThrottle(exception.InnerException))
        {
            return ResendConfirmationResult.Neutral;
        }
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable while resending the confirmation message.");
            return ResendConfirmationResult.DependencyUnavailable;
        }
    }

    private static bool IsDuplicateThrottle(Exception? exception)
    {
        return exception switch
        {
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
                when postgres.ConstraintName?.Contains("ConfirmationThrottle", StringComparison.Ordinal) == true => true,
            SqliteException { SqliteExtendedErrorCode: 2067 } sqlite
                when sqlite.Message.Contains("ConfirmationThrottle", StringComparison.Ordinal) => true,
            _ => false,
        };
    }
}
