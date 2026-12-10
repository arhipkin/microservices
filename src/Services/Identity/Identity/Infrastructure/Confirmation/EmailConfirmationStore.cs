using System.Text;
using Identity.Application.Confirmation;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Confirmation;

internal sealed class EmailConfirmationStore(
    IdentityDatabase database,
    UserManager<IdentityUser> users,
    ILogger<EmailConfirmationStore> logger) : IEmailConfirmationStore
{
    private const int MaxWriteAttempts = 2;

    public async Task<EmailConfirmationResult> ConfirmAsync(string userId, string token, CancellationToken ct)
    {
        string confirmationToken;
        try
        {
            confirmationToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return EmailConfirmationResult.InvalidOrExpired;
        }

        try
        {
            ct.ThrowIfCancellationRequested();
            IdentityUser? account = await users.FindByIdAsync(userId);
            if (account is null)
            {
                return EmailConfirmationResult.InvalidOrExpired;
            }

            for (int writes = 0; ; writes++)
            {
                ct.ThrowIfCancellationRequested();
                if (account.EmailConfirmed || writes == MaxWriteAttempts)
                {
                    bool valid = await users.VerifyUserTokenAsync(account, users.Options.Tokens.EmailConfirmationTokenProvider,
                        UserManager<IdentityUser>.ConfirmEmailTokenPurpose, confirmationToken);
                    if (!valid)
                    {
                        return EmailConfirmationResult.InvalidOrExpired;
                    }

                    if (account.EmailConfirmed)
                    {
                        return EmailConfirmationResult.Confirmed;
                    }

                    logger.LogWarning("Concurrent account updates prevented email confirmation.");
                    return EmailConfirmationResult.DependencyUnavailable;
                }

                IdentityResult result = await users.ConfirmEmailAsync(account, confirmationToken);
                if (result.Succeeded)
                {
                    return EmailConfirmationResult.Confirmed;
                }

                if (!result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
                {
                    return EmailConfirmationResult.InvalidOrExpired;
                }

                // UserManager has already modified the tracked user in memory; reload before trusting its state.
                var entry = database.Entry(account);
                await entry.ReloadAsync(ct);
                if (entry.State == EntityState.Detached)
                {
                    return EmailConfirmationResult.InvalidOrExpired;
                }
            }
        }
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable during email confirmation.");
            return EmailConfirmationResult.DependencyUnavailable;
        }
    }
}
