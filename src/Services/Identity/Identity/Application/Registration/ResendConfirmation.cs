using System.Net.Mail;

namespace Identity.Application.Registration;

/// <summary>Requests a new confirmation message without revealing the account state.</summary>
public sealed class ResendConfirmation(IResendConfirmationStore store)
{
    public Task<ResendConfirmationResult> ExecuteAsync(
        string email, RequestCorrelation correlation, CancellationToken ct)
    {
        if (!MailAddress.TryCreate(email, out MailAddress? address) || address.Address != email)
        {
            return Task.FromResult(ResendConfirmationResult.InvalidInput);
        }

        return store.ResendAsync(email, correlation, ct);
    }
}
