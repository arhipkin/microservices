using System.Net.Mail;

namespace Identity.Application.Registration;

/// <summary>Applies self-registration policy before creating an account and its confirmation request.</summary>
public sealed class RegisterAccount(RegistrationPolicy policy, IRegistrationStore store)
{
    public Task<RegistrationResult> ExecuteAsync(
        string email, string password, RequestCorrelation correlation, CancellationToken ct)
    {
        if (!policy.Enabled)
        {
            return Task.FromResult(RegistrationResult.Disabled);
        }

        if (!MailAddress.TryCreate(email, out MailAddress? address) || address.Address != email)
        {
            return Task.FromResult(RegistrationResult.InvalidInput);
        }

        return store.CreateWithConfirmationAsync(email, password, correlation, ct);
    }
}
