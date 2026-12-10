using System.Text;
using Identity.Application.Confirmation;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace Identity.Infrastructure.Confirmation;

internal sealed class EmailConfirmationStore(
    UserManager<IdentityUser> users,
    ILogger<EmailConfirmationStore> logger) : IEmailConfirmationStore
{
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
            IdentityUser? account = await users.FindByIdAsync(userId);
            if (account is null)
            {
                return EmailConfirmationResult.InvalidOrExpired;
            }

            IdentityResult result = await users.ConfirmEmailAsync(account, confirmationToken);
            return result.Succeeded
                ? EmailConfirmationResult.Confirmed
                : EmailConfirmationResult.InvalidOrExpired;
        }
        catch (Exception exception) when (DatabaseFailures.IsAvailabilityFailure(exception))
        {
            logger.LogWarning("Identity database was unavailable during email confirmation.");
            return EmailConfirmationResult.DependencyUnavailable;
        }
    }
}
