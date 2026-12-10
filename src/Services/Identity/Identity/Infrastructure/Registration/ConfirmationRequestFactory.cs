using System.Text;
using Identity.Application.Registration;
using Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace Identity.Infrastructure.Registration;

internal sealed class ConfirmationRequestFactory(UserManager<IdentityUser> users, ConfirmationSettings confirmation)
{
    public async Task<ConfirmationRequest> CreateAsync(
        IdentityUser account, string recipientEmail, DateTime issuedAtUtc, RequestCorrelation correlation)
    {
        string token = await users.GenerateEmailConfirmationTokenAsync(account);
        string url = QueryHelpers.AddQueryString(
            new Uri(confirmation.GatewayOrigin, "/identity/confirm-email").AbsoluteUri,
            new Dictionary<string, string?>
            {
                ["userId"] = account.Id,
                ["token"] = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token)),
            });

        return new ConfirmationRequest
        {
            MessageId = Guid.NewGuid(),
            RecipientEmail = recipientEmail,
            ConfirmationUrl = url,
            ExpiresAtUtc = issuedAtUtc + confirmation.Lifetime,
            CorrelationId = correlation.Id,
            TraceParent = correlation.TraceParent,
            TraceState = correlation.TraceState,
            NextAttemptAtUtc = issuedAtUtc,
        };
    }
}
