using System.Data;
using Identity.Application.Registration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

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
            IdentityUser? account = await users.FindByEmailAsync(email);
            if (account is null || account.EmailConfirmed)
            {
                return ResendConfirmationResult.Neutral;
            }

            DateTime? lastRequestedAtUtc = await database.ConfirmationThrottles
                .Where(row => row.UserId == account.Id)
                .Select(row => (DateTime?)row.LastRequestedAtUtc)
                .SingleOrDefaultAsync(ct);
            if (IsWithinPause(lastRequestedAtUtc, clock.GetUtcNow().UtcDateTime))
            {
                return ResendConfirmationResult.Neutral;
            }

            await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            // Recheck eligibility and hold the user row until commit, serializing this operation
            // with email confirmation and other resends for the same account without changing its status.
            int pending = await database.Users
                .Where(user => user.Id == account.Id && !user.EmailConfirmed && user.NormalizedEmail == account.NormalizedEmail)
                .ExecuteUpdateAsync(update => update.SetProperty(user => user.EmailConfirmed, false), ct);
            if (pending == 0)
            {
                return ResendConfirmationResult.Neutral;
            }

            DateTime issuedAtUtc = clock.GetUtcNow().UtcDateTime;
            ConfirmationThrottle? throttle = await database.ConfirmationThrottles.FindAsync([account.Id], ct);
            if (IsWithinPause(throttle?.LastRequestedAtUtc, issuedAtUtc))
            {
                return ResendConfirmationResult.Neutral;
            }

            await database.Entry(account).ReloadAsync(ct);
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
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable while resending the confirmation message.");
            return ResendConfirmationResult.DependencyUnavailable;
        }
    }

    private bool IsWithinPause(DateTime? lastRequestedAtUtc, DateTime nowUtc)
    {
        return lastRequestedAtUtc is { } lastRequested && nowUtc - lastRequested < confirmation.ResendPause;
    }
}
